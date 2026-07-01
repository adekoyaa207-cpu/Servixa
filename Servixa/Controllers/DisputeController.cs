using Microsoft.AspNetCore.Mvc;
using Servixa.Models.Data;
using Servixa.Models.Enums;
using Servixa.Services;

namespace Servixa.Controllers
{
    public class DisputeController : Controller
    {
        private readonly AppDbContext _context;
        private readonly ServixaEngine _engine;

        public DisputeController(AppDbContext context, ServixaEngine engine)
        {
            _context = context;
            _engine = engine;
        }

        // GET — show dispute form
        public IActionResult Open(int id)
        {
            var myId = HttpContext.Session.GetInt32("UserId");
            if (myId == null) return RedirectToAction("Login", "Auth");

            var job = _context.Jobs.Find(id);
            if (job == null) return NotFound();

            // Only customer of this job can open dispute
            if (job.CustomerId != myId)
            {
                TempData["Error"] = "Unauthorized.";
                return RedirectToAction("History", "Job");
            }

            // Must be paid status
            if (job.Status != JobStatus.Paid)
            {
                TempData["Error"] = "You can only open a dispute on a paid job.";
                return RedirectToAction("History", "Job");
            }

            // Check if dispute already exists
            bool alreadyOpen = _context.Disputes.Any(d => d.JobId == id);
            if (alreadyOpen)
            {
                TempData["Error"] = "A dispute is already open for this job.";
                return RedirectToAction("History", "Job");
            }

            var artisan = _context.Users.Find(job.ArtisanId);
            ViewBag.Job = job;
            ViewBag.Artisan = artisan;
            return View();
        }

        // POST — submit dispute
        [HttpPost]
        public IActionResult Open(int jobId, string reason)
        {
            var myId = HttpContext.Session.GetInt32("UserId");
            if (myId == null) return RedirectToAction("Login", "Auth");

            var job = _context.Jobs.Find(jobId);
            if (job == null || job.CustomerId != myId)
            {
                TempData["Error"] = "Unauthorized.";
                return RedirectToAction("History", "Job");
            }

            if (string.IsNullOrWhiteSpace(reason))
            {
                TempData["Error"] = "Please explain your complaint.";
                ViewBag.Job = job;
                ViewBag.Artisan = _context.Users.Find(job.ArtisanId);
                return View();
            }

            // Open dispute — payment stays held
            job.Status = JobStatus.Disputed;

            _context.Disputes.Add(new Dispute
            {
                JobId = jobId,
                Reason = reason,
                Status = DisputeStatus.Open
            });

            // Notify artisan
            _context.Messages.Add(new Message
            {
                SenderId = myId.Value,
                ReceiverId = job.ArtisanId,
                Content = $"⚖️ A dispute has been opened on Job #{jobId}. Reason: {reason}. The admin will review and decide.",
                CreatedAt = DateTime.Now,
                IsRead = false
            });

            _context.SaveChanges();

            TempData["Success"] = "Dispute opened. Admin will review and contact both parties.";
            return RedirectToAction("History", "Job");
        }
    }
}