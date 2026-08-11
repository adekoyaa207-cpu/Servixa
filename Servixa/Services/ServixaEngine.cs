using Servixa.Models.Data;
using Servixa.Models.Enums;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Servixa.Services
{
    public class ServixaEngine
    {
        private readonly AppDbContext _context;

        public ServixaEngine(AppDbContext context)
        {
            _context = context;
        }

        // ============================
        // NOTIFICATIONS
        // ============================

        public void AddNotification(int userId, string icon, string message, string link, string type)
        {
            _context.Notifications.Add(new Notification
            {
                UserId = userId,
                Icon = icon,
                Message = message,
                Link = link,
                Type = type,
                IsRead = false,
                CreatedAt = DateTime.UtcNow
            });
            _context.SaveChanges();
        }

        // ============================
        // USER MANAGEMENT
        // ============================

        public List<User> GetAllUsers()
        {
            return _context.Users.ToList();
        }

        public void BanUser(int userId)
        {
            var user = _context.Users.FirstOrDefault(u => u.Id == userId);
            if (user != null)
            {
                user.IsBanned = true;
                _context.SaveChanges();
            }
        }

        public void UnbanUser(int userId)
        {
            var user = _context.Users.FirstOrDefault(u => u.Id == userId);
            if (user != null)
            {
                user.IsBanned = false;
                user.StrikeCount = 0;
                user.FlagCount = 0;
                user.IsSuspended = false;
                user.IsDmRestricted = false;
                user.DmRestrictedUntil = null;
                _context.SaveChanges();
            }
        }

        // ============================
        // JOB SYSTEM
        // ============================

        public Job CreateJob(int customerId, int artisanId, string description, decimal price)
        {
            var user = _context.Users.FirstOrDefault(u => u.Id == customerId);

            if (user == null || user.IsBanned)
                throw new Exception("User not allowed");

            var job = new Job
            {
                CustomerId = customerId,
                ArtisanId = artisanId,
                Description = description,
                AgreedPrice = price,
                Status = JobStatus.Pending,
                CreatedAt = DateTime.UtcNow
            };

            _context.Jobs.Add(job);
            _context.SaveChanges();

            // Notify artisan of new job
            var customer = _context.Users.FirstOrDefault(u => u.Id == customerId);
            AddNotification(artisanId, "🔧",
                $"{customer?.Name ?? "A customer"} booked you for a job",
                "/Job/History", "job");

            return job;
        }

        public void CompleteJob(int jobId)
        {
            var job = _context.Jobs.FirstOrDefault(j => j.Id == jobId);

            if (job == null)
                throw new Exception("Job not found");

            job.Status = JobStatus.Completed;

            var artisan = _context.Users.FirstOrDefault(u => u.Id == job.ArtisanId);
            if (artisan != null)
            {
                artisan.TrustScore += 5;
            }

            _context.SaveChanges();

            // Notify artisan
            AddNotification(job.ArtisanId, "✅",
                "A job was marked as completed. Your trust score increased by 5.",
                "/Job/History", "job");
        }

        // ============================
        // DISPUTES
        // ============================

        public Dispute OpenDispute(int jobId, string reason)
        {
            var job = _context.Jobs.FirstOrDefault(j => j.Id == jobId);

            if (job == null)
                throw new Exception("Job not found");

            job.Status = JobStatus.Disputed;

            var dispute = new Dispute
            {
                JobId = jobId,
                Reason = reason,
                Status = DisputeStatus.Open
            };

            _context.Disputes.Add(dispute);
            _context.SaveChanges();

            // Notify both parties
            AddNotification(job.ArtisanId, "⚖️",
                $"A dispute was opened on Job #{jobId}",
                "/Job/History", "dispute");
            AddNotification(job.CustomerId, "⚖️",
                $"Your dispute on Job #{jobId} has been opened",
                "/Job/History", "dispute");

            return dispute;
        }

        public void ResolveDispute(int jobId, ResolutionType resolution)
        {
            var dispute = _context.Disputes.FirstOrDefault(d => d.JobId == jobId);
            var payment = _context.Payments.FirstOrDefault(p => p.JobId == jobId);
            var job = _context.Jobs.FirstOrDefault(j => j.Id == jobId);

            if (dispute == null || payment == null)
                throw new Exception("Invalid dispute/payment");

            dispute.Status = DisputeStatus.Resolved;
            dispute.ResolutionType = resolution;
            dispute.Resolution = resolution switch
            {
                ResolutionType.Refund => "Refunded",
                ResolutionType.Release => "Released",
                ResolutionType.Split => "Split",
                _ => resolution.ToString()
            };

            switch (resolution)
            {
                case ResolutionType.Refund:
                    payment.Status = PaymentStatus.Refunded;
                    break;
                case ResolutionType.Release:
                    payment.Status = PaymentStatus.Released;
                    break;
                case ResolutionType.Split:
                    payment.Status = PaymentStatus.Split;
                    break;
            }

            if (job != null)
            {
                job.Status = Servixa.Models.Enums.JobStatus.Completed;
                var artisan = _context.Users.FirstOrDefault(u => u.Id == job.ArtisanId);

                if (artisan != null)
                {
                    if (resolution == ResolutionType.Refund)
                    {
                        artisan.TrustScore = Math.Max(0, artisan.TrustScore - 20);
                        artisan.StrikeCount += 1;
                        AddNotification(job.ArtisanId, "💰",
                            $"Money has been refunded to the customer for Job #{jobId}. Trust score -20.",
                            "/Job/History", "dispute");
                        AddNotification(job.CustomerId, "💰",
                            $"Money has been refunded to you for Job #{jobId}.",
                            "/Wallet/Index", "dispute");
                    }
                    else if (resolution == ResolutionType.Split)
                    {
                        artisan.TrustScore = Math.Max(0, artisan.TrustScore - 10);
                        AddNotification(job.ArtisanId, "⚖️",
                            $"The payment for Job #{jobId} has been split between you and the customer. Trust score -10.",
                            "/Job/History", "dispute");
                        AddNotification(job.CustomerId, "⚖️",
                            $"The payment for Job #{jobId} has been split between you and the artisan.",
                            "/Wallet/Index", "dispute");
                    }
                    else
                    {
                        AddNotification(job.ArtisanId, "✅",
                            $"Money has been released to you for Job #{jobId}.",
                            "/Wallet/Index", "dispute");
                        AddNotification(job.CustomerId, "✅",
                            $"Money has been released to the artisan for Job #{jobId}.",
                            "/Job/History", "dispute");
                    }

                    if (artisan.StrikeCount >= 3)
                        artisan.IsBanned = true;
                }
            }

            _context.SaveChanges();
        }

        // ============================
        // PAYMENT SYSTEM
        // ============================

        public Payment HoldPayment(int jobId, decimal amount)
        {
            var payment = new Payment
            {
                JobId = jobId,
                Amount = amount,
                Status = PaymentStatus.Held
            };

            _context.Payments.Add(payment);
            _context.SaveChanges();

            var job = _context.Jobs.FirstOrDefault(j => j.Id == jobId);
            if (job != null)
            {
                AddNotification(job.ArtisanId, "🔒",
                    $"₦{amount:N0} has been placed in escrow for Job #{jobId}",
                    "/Wallet/Index", "escrow");
            }

            return payment;
        }

        // ============================
        // MESSAGING SYSTEM
        // ============================

        public Message SendMessage(int senderId, int receiverId, string content)
        {
            var user = _context.Users.FirstOrDefault(u => u.Id == senderId);

            if (user == null || user.IsBanned)
                throw new Exception("Your account has been disabled.");

            if (user.IsSuspended)
                throw new Exception("Your account is suspended. Please appeal to continue using Servixa.");

            if (user.IsDmRestricted)
            {
                if (user.DmRestrictedUntil.HasValue && DateTime.UtcNow < user.DmRestrictedUntil.Value)
                {
                    var remaining = user.DmRestrictedUntil.Value - DateTime.UtcNow;
                    string timeLeft = remaining.TotalHours >= 1
                        ? $"{(int)remaining.TotalHours} hour(s)"
                        : $"{(int)remaining.TotalMinutes} minute(s)";
                    throw new Exception($"You are restricted from sending messages for {timeLeft}.");
                }
                else
                {
                    user.IsDmRestricted = false;
                    user.DmRestrictedUntil = null;
                    _context.SaveChanges();
                }
            }

            var text = content.ToLower();
            bool hasPhone = System.Text.RegularExpressions.Regex.IsMatch(content, @"\b0[7-9][0-1]\d{8}\b");
            bool hasSocialMedia = text.Contains("whatsapp") || text.Contains("telegram") ||
                                  text.Contains("instagram") || text.Contains("snapchat");
            bool hasEmail = text.Contains("@gmail") || text.Contains("@yahoo") ||
                            text.Contains("@hotmail");
            bool hasCallMe = text.Contains("call me") || text.Contains("text me") ||
                             text.Contains("contact me outside");

            bool isFlagged = hasPhone || hasSocialMedia || hasEmail || hasCallMe;

            if (isFlagged)
            {
                user.FlagCount += 1;
                _context.SaveChanges();

                string warningMsg;
                string notifMsg;

                if (user.FlagCount <= 2)
                {
                    warningMsg = $"⚠️ Warning ({user.FlagCount}/2): Your message was blocked. Sharing contact info outside Servixa violates our rules.";
                    notifMsg = $"⚠️ Warning {user.FlagCount}/2: Your message was blocked for sharing contact info.";
                }
                else if (user.FlagCount <= 4)
                {
                    user.IsDmRestricted = true;
                    user.DmRestrictedUntil = DateTime.UtcNow.AddHours(24);
                    _context.SaveChanges();
                    warningMsg = $"🚫 Strike {user.FlagCount}: Your message was blocked. You are restricted from messaging for 24 hours.";
                    notifMsg = $"🚫 Strike {user.FlagCount}: Message blocked. You have a 24-hour messaging restriction.";
                }
                else if (user.FlagCount <= 6)
                {
                    user.IsDmRestricted = true;
                    user.DmRestrictedUntil = DateTime.UtcNow.AddDays(7);
                    _context.SaveChanges();
                    warningMsg = $"🚫 Strike {user.FlagCount}: Your message was blocked. You are restricted from messaging for 7 days.";
                    notifMsg = $"🚫 Strike {user.FlagCount}: Message blocked. You have a 7-day messaging restriction.";
                }
                else if (user.FlagCount <= 8)
                {
                    user.IsSuspended = true;
                    user.SuspensionReason = "Repeated sharing of contact information outside Servixa.";
                    _context.SaveChanges();
                    warningMsg = $"⛔ Strike {user.FlagCount}: Your account has been suspended. Submit an appeal to continue using Servixa.";
                    notifMsg = $"⛔ Strike {user.FlagCount}: Your account has been suspended for repeated violations.";
                }
                else
                {
                    user.IsBanned = true;
                    user.IsSuspended = true;
                    _context.SaveChanges();
                    warningMsg = "⛔ Your account has been permanently disabled due to continued violations.";
                    notifMsg = "⛔ Your account has been permanently disabled.";
                }

                // Save notification so user sees it in notification page
                AddNotification(senderId, "⚠️", notifMsg, "/Message/Index", "warning");

                throw new Exception(warningMsg);
            }

            // Clean message — save and notify receiver
            var message = new Message
            {
                SenderId = senderId,
                ReceiverId = receiverId,
                Content = content,
                IsFlagged = false,
                CreatedAt = DateTime.UtcNow,
                IsRead = false
            };

            _context.Messages.Add(message);
            _context.SaveChanges();

            // Notify receiver
            var sender = _context.Users.FirstOrDefault(u => u.Id == senderId);
            AddNotification(receiverId, "💬",
                $"{sender?.Name ?? "Someone"} sent you a message",
                $"/Message/Chat/{senderId}", "message");

            return message;
        }

        public List<Message> GetAllMessages()
        {
            return _context.Messages.ToList();
        }

        // ============================
        // POST INTERACTIONS
        // ============================

        public void NotifyLike(int likerId, int postOwnerId, int postId)
        {
            if (likerId == postOwnerId) return;
            var liker = _context.Users.FirstOrDefault(u => u.Id == likerId);
            AddNotification(postOwnerId, "❤️",
                $"{liker?.Name ?? "Someone"} liked your post",
                $"/Post/Detail/{postId}", "like");
        }

        public void NotifySave(int saverId, int postOwnerId, int postId)
        {
            if (saverId == postOwnerId) return;
            var saver = _context.Users.FirstOrDefault(u => u.Id == saverId);
            AddNotification(postOwnerId, "🔖",
                $"{saver?.Name ?? "Someone"} saved your post",
                $"/Post/Detail/{postId}", "save");
        }

        public void NotifyComment(int commenterId, int postOwnerId, int postId)
        {
            if (commenterId == postOwnerId) return;
            var commenter = _context.Users.FirstOrDefault(u => u.Id == commenterId);
            AddNotification(postOwnerId, "💬",
                $"{commenter?.Name ?? "Someone"} commented on your post",
                $"/Post/Detail/{postId}", "comment");
        }

        // ============================
        // AUTO NO-SHOW SYSTEM
        // ============================

        public void CheckForNoShow()
        {
            var jobs = _context.Jobs.ToList();

            foreach (var job in jobs)
            {
                if (job.Status == JobStatus.Pending)
                {
                    var timePassed = DateTime.UtcNow - job.CreatedAt;

                    if (timePassed.TotalMinutes > 30)
                    {
                        var payment = _context.Payments.FirstOrDefault(p => p.JobId == job.Id);

                        if (payment != null && payment.Status == PaymentStatus.Held)
                        {
                            payment.Status = PaymentStatus.Refunded;
                            job.Status = JobStatus.Disputed;

                            var artisan = _context.Users.FirstOrDefault(u => u.Id == job.ArtisanId);

                            if (artisan != null)
                            {
                                artisan.TrustScore = Math.Max(0, artisan.TrustScore - 20);
                                artisan.StrikeCount += 1;

                                if (artisan.StrikeCount >= 3)
                                    artisan.IsBanned = true;

                                AddNotification(job.ArtisanId, "⚠️",
                                    $"Job #{job.Id} was marked as no-show. Trust score -20.",
                                    "/Job/History", "warning");
                                AddNotification(job.CustomerId, "💰",
                                    $"Your payment for Job #{job.Id} has been refunded due to no-show.",
                                    "/Wallet/Index", "payment");
                            }
                        }
                    }
                }
            }

            _context.SaveChanges();
        }

        // ============================
        // RATING SYSTEM
        // ============================

        public void RateArtisan(int jobId, int customerId, int stars, string review)
        {
            var job = _context.Jobs.FirstOrDefault(j => j.Id == jobId);

            if (job == null)
                throw new Exception("Job not found");

            if (job.CustomerId != customerId)
                throw new Exception("Only the customer can rate this job");

            if (job.Status != JobStatus.Completed)
                throw new Exception("Can only rate completed jobs");

            bool alreadyRated = _context.Ratings.Any(r => r.JobId == jobId);
            if (alreadyRated)
                throw new Exception("Already rated");

            if (stars < 1 || stars > 5)
                throw new Exception("Stars must be between 1 and 5");

            var rating = new Rating
            {
                JobId = jobId,
                ArtisanId = job.ArtisanId,
                CustomerId = customerId,
                Stars = stars,
                Review = review,
                CreatedAt = DateTime.UtcNow
            };

            _context.Ratings.Add(rating);

            var artisan = _context.Users.FirstOrDefault(u => u.Id == job.ArtisanId);
            if (artisan != null)
            {
                int boost = stars switch
                {
                    5 => +10,
                    4 => +5,
                    3 => 0,
                    2 => -3,
                    1 => -5,
                    _ => 0
                };
                artisan.TrustScore = Math.Max(0, artisan.TrustScore + boost);

                var customer = _context.Users.FirstOrDefault(u => u.Id == customerId);
                var starStr = new string('★', stars) + new string('☆', 5 - stars);
                string trustChange = boost > 0 ? $"+{boost}" : boost.ToString();
                AddNotification(job.ArtisanId, "⭐",
                    $"{customer?.Name ?? "A customer"} rated you {starStr}. Trust score {trustChange}.",
                    "/Profile/Index", "rating");
            }

            _context.SaveChanges();
        }

        public double GetArtisanRating(int artisanId)
        {
            var ratings = _context.Ratings.Where(r => r.ArtisanId == artisanId).ToList();
            if (!ratings.Any()) return 0;
            return Math.Round(ratings.Average(r => r.Stars), 1);
        }

        public List<Rating> GetArtisanReviews(int artisanId)
        {
            return _context.Ratings
                .Where(r => r.ArtisanId == artisanId)
                .OrderByDescending(r => r.CreatedAt)
                .ToList();
        }

        // ============================
        // SEARCH / FILTER
        // ============================

        public List<User> GetArtisansBySkill(string skill, string? lga = null, string? state = null)
        {
            var query = _context.Users
                .Where(u => u.Role == "Artisan" && !u.IsBanned);

            if (!string.IsNullOrEmpty(skill))
                query = query.Where(u => u.Skill.ToLower().Contains(skill.ToLower()));

            if (!string.IsNullOrEmpty(lga))
                query = query.Where(u => u.LGA.ToLower() == lga.ToLower());

            if (!string.IsNullOrEmpty(state))
                query = query.Where(u => u.State.ToLower() == state.ToLower());

            return query.OrderByDescending(u => u.TrustScore).ToList();
        }

        // ============================
        // WALLET WITHDRAW
        // ============================

        public void WithdrawFromWallet(int userId, decimal amount)
        {
            var user = _context.Users.FirstOrDefault(u => u.Id == userId);

            if (user == null)
                throw new Exception("User not found");

            if (amount <= 0)
                throw new Exception("Invalid amount");

            if (user.WalletBalance < amount)
                throw new Exception("Insufficient balance");

            user.WalletBalance -= amount;

            _context.Transactions.Add(new Transaction
            {
                UserId = userId,
                Amount = -amount,
                Type = "Withdrawal",
                Description = $"Withdrawal of ₦{amount:N0}",
                CreatedAt = DateTime.UtcNow
            });

            _context.SaveChanges();
        }

        // ============================
        // JOB HISTORY
        // ============================

        public List<Job> GetJobHistory(int userId)
        {
            return _context.Jobs
                .Where(j => j.CustomerId == userId || j.ArtisanId == userId)
                .OrderByDescending(j => j.CreatedAt)
                .ToList();
        }
    }
}