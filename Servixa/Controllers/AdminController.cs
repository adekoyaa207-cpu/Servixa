using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Servixa.Models.Data;
using Servixa.Services;
namespace Servixa.Controllers
{
    public class AdminController : BaseController
    {
        private readonly AppDbContext _context;
        private readonly EmailService _emailService;
        private readonly ServixaEngine _engine;

        public AdminController(AppDbContext context, EmailService emailService, ServixaEngine engine) : base(context)
        {
            _context = context;
            _emailService = emailService;
            _engine = engine;
        }

        public IActionResult Dashboard()
        {
            var role = HttpContext.Session.GetString("UserRole");
            if (role != "Admin") return RedirectToAction("Login", "Auth");

            var users = _context.Users.ToList();

            ViewBag.Users = users;
            ViewBag.Flagged = _context.Messages.Where(m => m.IsFlagged).ToList();
            ViewBag.TotalUsers = users.Count;
            ViewBag.TotalArtisans = users.Count(u => u.Role == "Artisan");
            ViewBag.TotalCustomers = users.Count(u => u.Role == "Customer");
            ViewBag.BannedUsers = users.Count(u => u.IsBanned);
            ViewBag.TotalJobs = _context.Jobs.Count();
            ViewBag.TotalRevenue = _context.Transactions
                .Where(t => t.Type == "TopUp")
                 .AsEnumerable()
                .Sum(t => t.Amount);
            ViewBag.Disputes = _context.Disputes.ToList();
            ViewBag.PendingAppeals = _context.Appeals.Count(a => a.Status == "Pending");

            return View();
        }
        public IActionResult Users(string sort = "newest")
        {
            var users = sort == "oldest"
                ? _context.Users.OrderBy(u => u.Id).ToList()
                : _context.Users.OrderByDescending(u => u.Id).ToList();

            ViewBag.Sort = sort;
            return View(users);  // ← pass as model, not ViewBag
        }

        public IActionResult UserDetail(int id)
        {
            var role = HttpContext.Session.GetString("UserRole");
            if (role != "Admin") return RedirectToAction("Login", "Auth");

            var user = _context.Users.Find(id);
            if (user == null) return RedirectToAction("Users");

            var jobs = _context.Jobs
                .Where(j => j.ArtisanId == id || j.CustomerId == id)
                .OrderByDescending(j => j.CreatedAt)
                .ToList();

            var messages = _context.Messages
                .Include(m => m.Sender)
                .Include(m => m.Receiver)
                .Where(m => m.SenderId == id || m.ReceiverId == id)
                .OrderByDescending(m => m.CreatedAt)
                .Take(100)
                .ToList();

            var appeals = _context.Appeals
                .Where(a => a.UserId == id)
                .OrderByDescending(a => a.CreatedAt)
                .ToList();

            ViewBag.TargetUser = user;
            ViewBag.Jobs = jobs;
            ViewBag.Messages = messages;
            ViewBag.Appeals = appeals;
            return View();
        }

        public IActionResult Disputes()
        {
            var disputes = _context.Disputes
     .Include(d => d.Job)
     .OrderByDescending(d => d.Id)
     .ToList();

            // Load customer and artisan for each dispute manually
            var userIds = disputes
                .Where(d => d.Job != null)
                .SelectMany(d => new[] { d.Job!.CustomerId, d.Job!.ArtisanId })
                .Distinct()
                .ToList();

            var users = _context.Users
                .Where(u => userIds.Contains(u.Id))
                .ToDictionary(u => u.Id);

            ViewBag.Disputes = disputes;
            ViewBag.DisputeUsers = users;

            ViewBag.Disputes = disputes;
            return View();
        }


        [HttpGet]
        public IActionResult ResolveDispute(int id, string resolution)
        {
            var dispute = _context.Disputes
                .Include(d => d.Job)
                .FirstOrDefault(d => d.Id == id);

            if (dispute == null || dispute.Status != Servixa.Models.Enums.DisputeStatus.Open)
            {
                TempData["Error"] = "Dispute not found or already resolved.";
                return RedirectToAction("Disputes");
            }

            var job = dispute.Job;
            if (job == null)
            {
                TempData["Error"] = "Associated job not found.";
                return RedirectToAction("Disputes");
            }

            var customer = _context.Users.Find(job.CustomerId);
            var artisan = _context.Users.Find(job.ArtisanId);
            var amount = job.AgreedPrice;
            var resolutionLower = resolution.ToLower();

            // Same tiered fee as JobController.Release — applies only to money the artisan actually earns
            decimal feePercent = amount < 5000 ? 3 :
                                 amount <= 50000 ? 5 : 7;

            string customerMsg = "";
            string artisanMsg = "";
            Servixa.Models.Enums.ResolutionType resolutionType;

            switch (resolutionLower)
            {
                case "refund":
                    resolutionType = Servixa.Models.Enums.ResolutionType.Refund;
                    if (customer != null)
                    {
                        customer.WalletBalance += amount;
                        _context.Transactions.Add(new Transaction
                        {
                            UserId = customer.Id,
                            Amount = amount,
                            Type = "Refund",
                            Description = $"Dispute refund for Job #{job.Id}",
                            CreatedAt = DateTime.UtcNow
                        });
                    }
                    customerMsg = $"💰 Money has been refunded to you for Job #{job.Id} (₦{amount:N0}).";
                    artisanMsg = $"💰 Money has been refunded to the customer for Job #{job.Id}. No payment was released to you.";
                    TempData["Success"] = $"Refund of ₦{amount:N0} issued to customer.";
                    break;

                case "release":
                    resolutionType = Servixa.Models.Enums.ResolutionType.Release;
                    var releaseFee = Math.Round(amount * feePercent / 100, 2);
                    var artisanAmount = amount - releaseFee;
                    if (artisan != null)
                    {
                        artisan.WalletBalance += artisanAmount;
                        _context.Transactions.Add(new Transaction
                        {
                            UserId = artisan.Id,
                            Amount = artisanAmount,
                            Type = "Release",
                            Description = $"Dispute release for Job #{job.Id} (after {feePercent}% platform fee)",
                            CreatedAt = DateTime.UtcNow
                        });
                    }
                    customerMsg = $"✅ Money has been released to the artisan for Job #{job.Id}.";
                    artisanMsg = $"✅ Money has been released to you for Job #{job.Id} (₦{artisanAmount:N0} after {feePercent}% platform fee).";
                    TempData["Success"] = $"Payment of ₦{artisanAmount:N0} released to artisan (₦{releaseFee:N0} platform fee deducted).";
                    break;

                case "split":
                    resolutionType = Servixa.Models.Enums.ResolutionType.Split;
                    var half = Math.Floor(amount / 2);
                    var splitFeePercent = half < 5000 ? 3 :
                                          half <= 50000 ? 5 : 7;
                    var splitFee = Math.Round(half * splitFeePercent / 100, 2);
                    var artisanHalf = half - splitFee;
                    if (customer != null)
                    {
                        customer.WalletBalance += half;
                        _context.Transactions.Add(new Transaction
                        {
                            UserId = customer.Id,
                            Amount = half,
                            Type = "Refund",
                            Description = $"Dispute 50/50 split for Job #{job.Id}",
                            CreatedAt = DateTime.UtcNow
                        });
                    }
                    if (artisan != null)
                    {
                        artisan.WalletBalance += artisanHalf;
                        _context.Transactions.Add(new Transaction
                        {
                            UserId = artisan.Id,
                            Amount = artisanHalf,
                            Type = "Release",
                            Description = $"Dispute 50/50 split for Job #{job.Id} (after {feePercent}% platform fee)",
                            CreatedAt = DateTime.UtcNow
                        });
                    }
                    customerMsg = $"⚖️ Money has been split for Job #{job.Id}. ₦{half:N0} has been refunded to you.";
                    artisanMsg = $"⚖️ Money has been split for Job #{job.Id}. ₦{artisanHalf:N0} has been released to you (after {splitFeePercent}% platform fee).";
                    TempData["Success"] = $"Payment split: ₦{half:N0} to customer, ₦{artisanHalf:N0} to artisan (₦{splitFee:N0} platform fee deducted from artisan's share).";
                    break;

                default:
                    TempData["Error"] = "Invalid resolution type.";
                    return RedirectToAction("Disputes");
            }

            dispute.Status = Servixa.Models.Enums.DisputeStatus.Resolved;
            dispute.ResolutionType = resolutionType;
            dispute.Resolution = resolutionLower switch
            {
                "refund" => "Refunded to Customer",
                "release" => "Released to Artisan",
                "split" => "Split 50/50",
                _ => "Resolved"
            };

            if (customer != null)
                _engine.AddNotification(customer.Id, "⚖️", customerMsg, $"/Job/History", "dispute");
            if (artisan != null)
                _engine.AddNotification(artisan.Id, "⚖️", artisanMsg, $"/Job/History", "dispute");

            _context.SaveChanges();
            return RedirectToAction("Disputes");
        }
        public IActionResult Messages()
        {
            var adminId = HttpContext.Session.GetInt32("UserId");
            if (adminId == null) return RedirectToAction("Login", "Auth");

            var conversations = _context.Messages
                .Include(m => m.Sender)
                .Include(m => m.Receiver)
                .Where(m => m.SenderId == adminId || m.ReceiverId == adminId)
                .ToList()
                .GroupBy(m => m.SenderId == adminId ? m.ReceiverId : m.SenderId)
                .Select(g =>
                {
                    var last = g.OrderByDescending(m => m.CreatedAt).First();
                    var otherUser = last.SenderId == adminId ? last.Receiver : last.Sender;
                    return new
                    {
                        OtherUserId = otherUser?.Id ?? 0,
                        OtherUserName = otherUser?.Name ?? "Unknown",
                        OtherUserAvatar = otherUser?.ProfileImageUrl ?? "/images/default.png",
                        LastMessage = last.Content ?? (last.ImageUrl != null ? "📎 Media" : ""),
                        LastTime = last.CreatedAt
                    };
                })
                .OrderByDescending(c => c.LastTime)
                .ToList<object>();

            ViewBag.Conversations = conversations;
            ViewBag.AllUsers = _context.Users
                .Where(u => u.Role != "Admin")
                .OrderBy(u => u.Name)
                .ToList();

            return View();
        }

        public IActionResult Transactions(string sort = "newest")
        {
            var transactions = sort == "oldest"
                ? _context.Transactions.OrderBy(t => t.CreatedAt).ToList()
                : _context.Transactions.OrderByDescending(t => t.CreatedAt).ToList();

            ViewBag.Sort = sort;
            return View(transactions);  // ← pass as model, not ViewBag
        }

        public IActionResult Appeals()
        {
            var role = HttpContext.Session.GetString("UserRole");
            if (role != "Admin") return RedirectToAction("Login", "Auth");

            var appeals = _context.Appeals
                .Include(a => a.User)
                .OrderBy(a => a.Status == "Pending" ? 0 : 1)
                .ThenByDescending(a => a.CreatedAt)
                .ToList();

            ViewBag.Appeals = appeals;
            return View();
        }

        public async Task<IActionResult> ApproveAppeal(int id)
        {
            var role = HttpContext.Session.GetString("UserRole");
            if (role != "Admin") return RedirectToAction("Login", "Auth");

            var appeal = _context.Appeals.Include(a => a.User).FirstOrDefault(a => a.Id == id);
            if (appeal != null && appeal.User != null)
            {
                appeal.Status = "Approved";
                appeal.ResolvedAt = DateTime.UtcNow;

                appeal.User.IsBanned = false;
                appeal.User.StrikeCount = 0;
                appeal.User.SuspensionReason = "";
                _context.SaveChanges();

                try
                {
                    await _emailService.SendUnbannedEmailAsync(appeal.User.Email, appeal.User.Name);
                }
                catch { }
            }
            TempData["Success"] = "Appeal approved and user unbanned.";
            return RedirectToAction("Appeals");
        }

        public async Task<IActionResult> DenyAppeal(int id)
        {
            var role = HttpContext.Session.GetString("UserRole");
            if (role != "Admin") return RedirectToAction("Login", "Auth");

            var appeal = _context.Appeals.Include(a => a.User).FirstOrDefault(a => a.Id == id);
            if (appeal != null && appeal.User != null)
            {
                appeal.Status = "Denied";
                appeal.ResolvedAt = DateTime.UtcNow;
                _context.SaveChanges();

                try
                {
                    await _emailService.SendAppealDeniedEmailAsync(appeal.User.Email, appeal.User.Name);
                }
                catch { }
            }
            TempData["Success"] = "Appeal denied.";
            return RedirectToAction("Appeals");
        }

        public async Task<IActionResult> Ban(int id, string? returnFilter, string? reason)
        {
            var role = HttpContext.Session.GetString("UserRole");
            if (role != "Admin") return RedirectToAction("Login", "Auth");

            var user = _context.Users.Find(id);
            if (user != null)
            {
                user.IsBanned = true;
                user.SuspensionReason = string.IsNullOrWhiteSpace(reason)
                    ? "Violation of Servixa's community guidelines."
                    : reason;
                _context.SaveChanges();

                try
                {
                    await _emailService.SendBannedEmailAsync(user.Email, user.Name, user.SuspensionReason);
                }
                catch { }
            }
            TempData["Success"] = "User banned.";
            return returnFilter != null
                ? RedirectToAction("FilteredUsers", new { filter = returnFilter })
                : RedirectToAction("Dashboard");
        }

        public async Task<IActionResult> Unban(int id, string? returnFilter)
        {
            var role = HttpContext.Session.GetString("UserRole");
            if (role != "Admin") return RedirectToAction("Login", "Auth");

            var user = _context.Users.Find(id);
            if (user != null)
            {
                user.IsBanned = false;
                user.StrikeCount = 0;
                user.SuspensionReason = "";

                var pendingAppeal = _context.Appeals.FirstOrDefault(a => a.UserId == id && a.Status == "Pending");
                if (pendingAppeal != null)
                {
                    pendingAppeal.Status = "Approved";
                    pendingAppeal.ResolvedAt = DateTime.UtcNow;
                }

                _context.SaveChanges();

                try
                {
                    await _emailService.SendUnbannedEmailAsync(user.Email, user.Name);
                }
                catch { }
            }
            TempData["Success"] = "User unbanned.";
            return returnFilter != null
                ? RedirectToAction("FilteredUsers", new { filter = returnFilter })
                : RedirectToAction("Dashboard");
        }

        public IActionResult DeleteMessage(int id)
        {
            var msg = _context.Messages.Find(id);
            if (msg != null) { _context.Messages.Remove(msg); _context.SaveChanges(); }
            TempData["Success"] = "Message deleted.";
            return RedirectToAction("Dashboard");
        }
        public IActionResult FilteredUsers(string filter)
        {
            var role = HttpContext.Session.GetString("UserRole");
            if (role != "Admin") return RedirectToAction("Login", "Auth");

            var allUsers = _context.Users.ToList();

            List<Servixa.Models.Data.User>? users = null;
            List<Servixa.Models.Data.Job>? jobs = null;
            List<Servixa.Models.Data.Transaction>? topups = null;

            string title = filter switch
            {
                "artisan" => "Artisans",
                "customer" => "Customers",
                "banned" => "Banned Users",
                "jobs" => "All Jobs",
                "topups" => "Top-Up Transactions",
                _ => "All Users"
            };

            if (filter == "jobs")
            {
                jobs = _context.Jobs.OrderByDescending(j => j.CreatedAt).ToList();
            }
            else if (filter == "topups")
            {
                topups = _context.Transactions
                    .Where(t => t.Type == "TopUp")
                    .OrderByDescending(t => t.CreatedAt)
                    .ToList();
            }
            else
            {
                users = filter switch
                {
                    "artisan" => allUsers.Where(u => u.Role == "Artisan").ToList(),
                    "customer" => allUsers.Where(u => u.Role == "Customer").ToList(),
                    "banned" => allUsers.Where(u => u.IsBanned).ToList(),
                    _ => allUsers
                };
            }

            ViewBag.Filter = filter;
            ViewBag.Title = title;
            ViewBag.Users = users;
            ViewBag.Jobs = jobs;
            ViewBag.TopUps = topups;
            return View();
        }


        [HttpPost]
        public IActionResult AdminSendMessage(int toUserId, string content)
        {
            var adminId = HttpContext.Session.GetInt32("UserId");
            if (adminId == null) return RedirectToAction("Login", "Auth");

            if (string.IsNullOrWhiteSpace(content) || toUserId == 0)
            {
                TempData["Error"] = "Please select a user and enter a message.";
                return RedirectToAction("Messages");
            }

            try
            {
                _context.Messages.Add(new Message
                {
                    SenderId = adminId.Value,
                    ReceiverId = toUserId,
                    Content = content,
                    CreatedAt = DateTime.UtcNow,
                    IsRead = false
                });
                _context.SaveChanges();

                _engine.AddNotification(toUserId, "💬",
                    "You have a new message from Servixa Admin.",
                    "/Message/Chat/" + adminId.Value, "message");

                TempData["Success"] = "Message sent successfully.";
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Failed to send message: " + ex.Message;
            }

            return RedirectToAction("Messages");
        }

        public IActionResult WithdrawalRequests()
        {
            var role = HttpContext.Session.GetString("UserRole");
            if (role != "Admin") return RedirectToAction("Login", "Auth");

            var requests = _context.Transactions
                .Where(t => t.Type == "Withdrawal" && t.Description.Contains("processing"))
                .OrderBy(t => t.CreatedAt)
                .ToList();

            ViewBag.Requests = requests;
            return View();
        }

        [HttpPost]
        public IActionResult MarkWithdrawalPaid(int transactionId)
        {
            var role = HttpContext.Session.GetString("UserRole");
            if (role != "Admin") return RedirectToAction("Login", "Auth");

            var tx = _context.Transactions.Find(transactionId);
            if (tx != null)
            {
                tx.Description = tx.Description.Replace("processing", "completed — paid manually");
                _context.SaveChanges();
                TempData["Success"] = "Marked as paid.";
            }
            return RedirectToAction("WithdrawalRequests");
        }
    }
}