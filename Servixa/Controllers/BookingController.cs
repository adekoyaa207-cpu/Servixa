using Microsoft.AspNetCore.Mvc;
using Servixa.Models.Data;
using Servixa.Services;

namespace Servixa.Controllers
{
    public class BookingController : BaseController
    {
        private readonly AppDbContext _context;
        private readonly ServixaEngine _engine;

        public BookingController(AppDbContext context, ServixaEngine engine) : base(context)
        {
            _context = context;
            _engine = engine;
        }

        public IActionResult Create(int id)
        {
            var myId = HttpContext.Session.GetInt32("UserId");
            if (myId == null) return RedirectToAction("Login", "Auth");

            var artisan = _context.Users.Find(id);
            if (artisan == null) return NotFound();

            if (artisan.IsBanned || artisan.IsSuspended)
            {
                TempData["Error"] = "This artisan's account has been suspended for violating Servixa's community guidelines. You cannot book them at this time.";
                return RedirectToAction("View", "Profile", new { id = id });
            }

            if (artisan.IsDmRestricted && artisan.DmRestrictedUntil.HasValue && DateTime.UtcNow < artisan.DmRestrictedUntil.Value)
            {
                var remaining = artisan.DmRestrictedUntil.Value - DateTime.UtcNow;
                string timeLeft = remaining.TotalHours >= 1
                    ? $"{(int)remaining.TotalHours} hour(s)"
                    : $"{(int)remaining.TotalMinutes} minute(s)";
                TempData["Error"] = $"This artisan is currently unavailable for bookings due to a temporary restriction for {timeLeft}. Please try again later.";
                return RedirectToAction("View", "Profile", new { id = id });
            }

            if (myId == id)
            {
                TempData["Error"] = "You cannot book yourself.";
                return RedirectToAction("View", "Profile", new { id = id });
            }

            var services = _context.Services
                .Where(s => s.ArtisanId == id)
                .ToList();

            ViewBag.Artisan = artisan;
            ViewBag.Services = services;
            return View();
        }

        [HttpPost]
        public IActionResult Create(int artisanId, string description)
        {
            var myId = HttpContext.Session.GetInt32("UserId");
            if (myId == null) return RedirectToAction("Login", "Auth");

            var artisan = _context.Users.Find(artisanId);
            var customer = _context.Users.Find(myId);

            if (artisan == null || customer == null)
            {
                TempData["Error"] = "Invalid request.";
                return RedirectToAction("Create", new { id = artisanId });
            }

            // Block booking if artisan is banned, suspended or DM restricted
            if (artisan.IsBanned || artisan.IsSuspended)
            {
                TempData["Error"] = "This artisan's account has been suspended for violating Servixa's community guidelines. You cannot book them at this time.";
                return RedirectToAction("View", "Profile", new { id = artisanId });
            }

            if (artisan.IsDmRestricted && artisan.DmRestrictedUntil.HasValue && DateTime.UtcNow < artisan.DmRestrictedUntil.Value)
            {
                var remaining = artisan.DmRestrictedUntil.Value - DateTime.UtcNow;
                string timeLeft = remaining.TotalHours >= 1
                    ? $"{(int)remaining.TotalHours} hour(s)"
                    : $"{(int)remaining.TotalMinutes} minute(s)";
                TempData["Error"] = $"This artisan is currently unavailable for bookings. They are under a temporary restriction for {timeLeft} due to a violation of Servixa's community guidelines. Please try again later.";
                return RedirectToAction("View", "Profile", new { id = artisanId });
            }

            if (string.IsNullOrWhiteSpace(description))
            {
                TempData["Error"] = "Please describe the job.";
                ViewBag.Artisan = artisan;
                ViewBag.Services = _context.Services
                    .Where(s => s.ArtisanId == artisanId).ToList();
                return View();
            }

            var job = new Job
            {
                ArtisanId = artisanId,
                CustomerId = myId.Value,
                Description = description,
                AgreedPrice = 0,
                Status = Servixa.Models.Enums.JobStatus.Pending,
                CreatedAt = DateTime.UtcNow
            };

            _context.Jobs.Add(job);
            _context.SaveChanges();

            // Notify artisan via notification system
            _engine.AddNotification(artisanId, "🔧",
     $"{customer.Name} sent you a booking request: {description}",
     $"/Message/Chat/{myId.Value}", "job");

            // Also send as message
            // Also send as message
            _context.Messages.Add(new Message
            {
                SenderId = myId.Value,
                ReceiverId = artisanId,
                Content = $"📅 Booking request: {description}. Go to Job History to set your price.",
                CreatedAt = DateTime.UtcNow,
                IsRead = false,
                IsBookingRequest = true,
                JobId = job.Id
            });

            _context.SaveChanges();

            TempData["Success"] = "Booking request sent! Waiting for artisan to set price.";
            return RedirectToAction("Confirmation", new { jobId = job.Id });
        }

        [HttpPost]
        public IActionResult SetPrice(int jobId, decimal price)
        {
            var myId = HttpContext.Session.GetInt32("UserId");
            if (myId == null) return RedirectToAction("Login", "Auth");

            var job = _context.Jobs.Find(jobId);
            if (job == null || job.ArtisanId != myId)
            {
                TempData["Error"] = "Unauthorized.";
                return RedirectToAction("History", "Job");
            }

            // Block price setting if job was never accepted
            if (job.Status == Servixa.Models.Enums.JobStatus.Pending)
            {
                TempData["Error"] = "You must accept the booking request before setting a price.";
                return RedirectToAction("History", "Job");
            }

            if (price <= 0)
            {
                TempData["Error"] = "Please enter a valid price.";
                return RedirectToAction("History", "Job");
            }

            job.AgreedPrice = price;
            job.Status = Servixa.Models.Enums.JobStatus.Accepted;
            _context.SaveChanges();

            var artisan = _context.Users.Find(myId);

            // Notify customer via notification
            _engine.AddNotification(job.CustomerId, "💰",
                $"{artisan?.Name ?? "Your artisan"} set a price of ₦{price:N0} for your job. Go to Job History to pay.",
                "/Job/History", "payment");

            // Also send as message
            _context.Messages.Add(new Message
            {
                SenderId = myId.Value,
                ReceiverId = job.CustomerId,
                Content = $"💰 I've set the price at ₦{price:N0}. Go to Job History to pay into escrow.",
                CreatedAt = DateTime.UtcNow,
                IsRead = false
            });

            _context.SaveChanges();

            TempData["Success"] = $"Price set to ₦{price:N0}. Customer has been notified.";
            return RedirectToAction("History", "Job");
        }

        public IActionResult Confirmation(int jobId)
        {
            var myId = HttpContext.Session.GetInt32("UserId");
            if (myId == null) return RedirectToAction("Login", "Auth");

            var job = _context.Jobs.Find(jobId);
            if (job == null) return NotFound();

            var artisan = _context.Users.Find(job.ArtisanId);
            ViewBag.Artisan = artisan;
            ViewBag.Job = job;
            return View();
        }
    }
}