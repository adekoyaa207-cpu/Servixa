using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Servixa.Models.Data;
using Servixa.Models.Enums;
using Servixa.Services;

namespace Servixa.Controllers
{
    public class JobController : BaseController
    {
        private readonly AppDbContext _context;
        private readonly ServixaEngine _engine;

        public JobController(AppDbContext context, ServixaEngine engine) : base(context)
        {
            _context = context;
            _engine = engine;
        }

        public IActionResult History()
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return RedirectToAction("Login", "Auth");

            var role = HttpContext.Session.GetString("UserRole");

            var jobs = role == "Artisan"
                ? _context.Jobs.Where(j => j.ArtisanId == userId).ToList()
                : _context.Jobs.Where(j => j.CustomerId == userId).ToList();

            // In JobController.cs History action, add this to ViewBag
            var disputes = _context.Disputes
                .Where(d => jobs.Select(j => j.Id).Contains(d.JobId))
                .ToDictionary(d => d.JobId);
            ViewBag.Disputes = disputes;

            foreach (var job in jobs)
            {
                job.Customer = _context.Users.Find(job.CustomerId);
                job.Artisan = _context.Users.Find(job.ArtisanId);
            }

            ViewBag.Role = role;
            ViewBag.SavedArtisanIds = _context.ArtisanContacts
                .Where(c => c.CustomerId == userId)
                .Select(c => c.ArtisanId)
                .ToList();

            var disputeMap = _context.Disputes
    .Where(d => jobs.Select(j => j.Id).Contains(d.JobId))
    .ToDictionary(d => d.JobId);
            ViewBag.DisputeMap = disputeMap;

            ViewBag.CurrentUserRole = HttpContext.Session.GetString("UserRole");

           
            return View(jobs.OrderByDescending(j => j.CreatedAt).ToList());
        }

        [HttpPost]
        public IActionResult MarkComplete(int jobId)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return RedirectToAction("Login", "Auth");

            var job = _context.Jobs.Find(jobId);
            if (job == null) return NotFound();

            // Only artisan or customer can mark complete
            if (job.ArtisanId != userId && job.CustomerId != userId)
            {
                TempData["Error"] = "Unauthorized.";
                return RedirectToAction("History");
            }

            // Use engine so trust score increases and notification fires
            try
            {
                _engine.CompleteJob(jobId);

                // Notify customer they can now rate
                _engine.AddNotification(job.CustomerId, "⭐",
                    $"Job completed! You can now rate your artisan.",
                    $"/Profile/View/{job.ArtisanId}", "rating");

                TempData["Success"] = "Job marked as complete.";
            }
            catch (Exception ex)
            {
                TempData["Error"] = ex.Message;
            }

            return RedirectToAction("History");
        }

        [HttpPost]
        public IActionResult Pay(int jobId)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return RedirectToAction("Login", "Auth");

            var job = _context.Jobs.Find(jobId);
            if (job == null || job.CustomerId != userId)
            {
                TempData["Error"] = "Unauthorized.";
                return RedirectToAction("History");
            }

            var customer = _context.Users.Find(userId);
            if (customer == null || customer.WalletBalance < job.AgreedPrice)
            {
                TempData["Error"] = "Insufficient wallet balance.";
                return RedirectToAction("History");
            }

            // Deduct from customer wallet
            customer.WalletBalance -= job.AgreedPrice;
            job.Status = JobStatus.Paid;

            // Hold payment
            _context.Payments.Add(new Payment
            {
                JobId = jobId,
                Amount = job.AgreedPrice,
                Status = PaymentStatus.Held
            });

            _context.SaveChanges();

            // Notify artisan payment is in escrow
            var payingCustomer = _context.Users.Find(userId);
            _engine.AddNotification(job.ArtisanId, "🔒",
                $"{payingCustomer?.Name ?? "A customer"} placed ₦{job.AgreedPrice:N0} into escrow for Job #{job.Id}. You can now start the work.",
                "/Job/History", "escrow");

            TempData["Success"] = "Payment sent to escrow successfully.";

            // Send automatic chat message to artisan
            var customerUser = _context.Users.Find(userId);
            _context.Messages.Add(new Message
            {
                SenderId = userId.Value,
                ReceiverId = job.ArtisanId,
                Content = $"💰 Payment of ₦{job.AgreedPrice:N0} has been placed into escrow. You can now start the job.",
                CreatedAt = DateTime.UtcNow,
                IsRead = false
            });
            _context.SaveChanges();

            return RedirectToAction("History");
        }

        [HttpPost]
        public IActionResult Release(int jobId)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return RedirectToAction("Login", "Auth");

            var job = _context.Jobs.Find(jobId);
            if (job == null || job.CustomerId != userId)
            {
                TempData["Error"] = "Unauthorized.";
                return RedirectToAction("History");
            }

            var payment = _context.Payments.FirstOrDefault(p => p.JobId == jobId);
            if (payment == null || payment.Status != PaymentStatus.Held)
            {
                TempData["Error"] = "No held payment found.";
                return RedirectToAction("History");
            }

            // Calculate fee
            decimal feePercent = payment.Amount < 5000 ? 3 :
                                 payment.Amount <= 50000 ? 5 : 7;
            decimal fee = Math.Round(payment.Amount * feePercent / 100, 2);
            decimal artisanAmount = payment.Amount - fee;

            // Release to artisan wallet
            var artisan = _context.Users.Find(job.ArtisanId);
            if (artisan != null)
            {
                artisan.WalletBalance += artisanAmount;
                artisan.TrustScore += 5;
            }

            payment.Status = PaymentStatus.Released;
            job.Status = JobStatus.Completed;

            // Transaction record for artisan — money received
            _context.Transactions.Add(new Transaction
            {
                UserId = job.ArtisanId,
                Amount = artisanAmount,
                Type = "Payment",
                Description = $"Payment received from {_context.Users.Find(userId)?.Name ?? "customer"} for Job #{job.Id}",
                CreatedAt = DateTime.UtcNow
            });

            // Transaction record for customer — money spent
            _context.Transactions.Add(new Transaction
            {
                UserId = userId.Value,
                Amount = -job.AgreedPrice,
                Type = "Payment",
                Description = $"Payment released to {artisan?.Name ?? "artisan"} for Job #{job.Id}",
                CreatedAt = DateTime.UtcNow
            });

            _context.SaveChanges();

            // Boost trust score through engine
            _engine.CompleteJob(jobId);

            // Notify artisan
            var releasingCustomer = _context.Users.Find(userId);
            _engine.AddNotification(job.ArtisanId, "💰",
                $"{releasingCustomer?.Name ?? "A customer"} released ₦{artisanAmount:N0} to your wallet for Job #{job.Id}.",
                "/Wallet/Index", "payment");

            // Notify customer they can rate
            _engine.AddNotification(job.CustomerId, "⭐",
                $"Payment released. You can now rate your artisan.",
                $"/Profile/View/{job.ArtisanId}", "rating");

            TempData["Success"] = "Payment released to artisan.";

            // Send automatic chat messages to both parties
            var customerUser2 = _context.Users.Find(userId);
            _context.Messages.Add(new Message
            {
                SenderId = userId.Value,
                ReceiverId = job.ArtisanId,
                Content = $"✅ Job confirmed done! ₦{artisanAmount:N0} has been released to your wallet for Job #{job.Id}.",
                CreatedAt = DateTime.UtcNow,
                IsRead = false
            });
            _context.SaveChanges();

            return RedirectToAction("History");
        }
        [HttpPost]
        public IActionResult AddArtisanContact(int artisanId)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return RedirectToAction("Login", "Auth");

            var role = HttpContext.Session.GetString("UserRole");
            if (role != "Customer")
            {
                TempData["Error"] = "Only customers can save artisans.";
                return RedirectToAction("History");
            }

            bool hasCompletedJob = _context.Jobs.Any(j =>
                j.CustomerId == userId &&
                j.ArtisanId == artisanId &&
                j.Status == Servixa.Models.Enums.JobStatus.Completed);

            if (!hasCompletedJob)
            {
                TempData["Error"] = "You can only save an artisan after a completed job.";
                return RedirectToAction("History");
            }

            bool alreadyAdded = _context.ArtisanContacts.Any(c =>
                c.CustomerId == userId && c.ArtisanId == artisanId);

            if (!alreadyAdded)
            {
                _context.ArtisanContacts.Add(new ArtisanContact
                {
                    CustomerId = userId.Value,
                    ArtisanId = artisanId
                });
                _context.SaveChanges();
                TempData["Success"] = "Artisan added to your contacts.";
            }

            return RedirectToAction("History");
        }

        [HttpGet]
        public IActionResult GetSavedArtisans()
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return Unauthorized();

            var saved = _context.ArtisanContacts
                .Include(c => c.Artisan)
                .Where(c => c.CustomerId == userId)
                .OrderByDescending(c => c.IsPinned)
                .ThenByDescending(c => c.CreatedAt)
                .Select(c => new
                {
                    id = c.ArtisanId,
                    name = c.Artisan!.Name,
                    avatar = c.Artisan.ProfileImageUrl,
                    skill = c.Artisan.Skill,
                    pinned = c.IsPinned
                })
                .ToList();

            return Json(saved);
        }

        [HttpPost]
        public IActionResult RemoveArtisanContact(int artisanId)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return Unauthorized();

            var contact = _context.ArtisanContacts
                .FirstOrDefault(ac => ac.CustomerId == userId.Value && ac.ArtisanId == artisanId);

            if (contact != null)
            {
                _context.ArtisanContacts.Remove(contact);
                _context.SaveChanges();
            }

            // Return JSON if AJAX request, redirect if form post
            if (Request.Headers["Content-Type"].ToString().Contains("application/x-www-form-urlencoded")
                && Request.Headers["X-Requested-With"].ToString() != "XMLHttpRequest"
                && !Request.Headers.ContainsKey("Fetch-Purpose"))
            {
                return RedirectToAction("History");
            }

            return Json(new { success = true });
        }

        [HttpPost]
        public IActionResult TogglePinArtisan(int artisanId)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return Unauthorized();

            var contact = _context.ArtisanContacts
                .FirstOrDefault(c => c.CustomerId == userId && c.ArtisanId == artisanId);

            if (contact != null)
            {
                contact.IsPinned = !contact.IsPinned;
                _context.SaveChanges();
                return Json(new { pinned = contact.IsPinned });
            }

            return NotFound();
        }
    }
}