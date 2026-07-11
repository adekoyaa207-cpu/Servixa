using Microsoft.AspNetCore.Mvc;
using Servixa.Models.Data;
using Servixa.Services;
namespace Servixa.Controllers
{
    public class AdminController : Controller
    {
        private readonly AppDbContext _context;
        private readonly ServixaEngine _engine = null!;
        public AdminController(AppDbContext context)
        {
            _context = context;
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

            return View();
        }
        public IActionResult Users()
        {
            var role = HttpContext.Session.GetString("UserRole");
            if (role != "Admin") return RedirectToAction("Login", "Auth");

            ViewBag.Users = _context.Users.ToList();
            return View();
        }

        public IActionResult Disputes()
        {
            var role = HttpContext.Session.GetString("UserRole");
            if (role != "Admin") return RedirectToAction("Login", "Auth");

            var disputes = _context.Disputes.ToList();
            foreach (var d in disputes)
            {
                d.Job = _context.Jobs.Find(d.JobId);
            }
            ViewBag.Disputes = disputes;
            return View();
        }
        public IActionResult ResolveDispute(int id, string resolution)
        {
            var role = HttpContext.Session.GetString("UserRole");
            if (role != "Admin") return RedirectToAction("Login", "Auth");

            var dispute = _context.Disputes.Find(id);
            if (dispute == null) return RedirectToAction("Disputes");

            var resolutionType = Enum.Parse<Servixa.Models.Enums.ResolutionType>(resolution);
            _engine.ResolveDispute(dispute.JobId, resolutionType);

            TempData["Success"] = $"Dispute #{id} resolved as {resolution}";
            return RedirectToAction("Disputes");
        }
        public IActionResult Messages()
        {
            var role = HttpContext.Session.GetString("UserRole");
            if (role != "Admin") return RedirectToAction("Login", "Auth");

            ViewBag.Flagged = _context.Messages.Where(m => m.IsFlagged).ToList();
            return View();
        }

        public IActionResult Transactions()
        {
            var role = HttpContext.Session.GetString("UserRole");
            if (role != "Admin") return RedirectToAction("Login", "Auth");

            ViewBag.Transactions = _context.Transactions
                .OrderByDescending(t => t.CreatedAt)
                .Take(50)
                .ToList();
            return View();
        }
        public IActionResult Ban(int id, string? returnFilter)
        {
            var user = _context.Users.Find(id);
            if (user != null) { user.IsBanned = true; _context.SaveChanges(); }
            TempData["Success"] = "User banned.";
            return returnFilter != null
                ? RedirectToAction("FilteredUsers", new { filter = returnFilter })
                : RedirectToAction("Dashboard");
        }

        public IActionResult Unban(int id, string? returnFilter)
        {
            var user = _context.Users.Find(id);
            if (user != null)
            {
                user.IsBanned = false;
                user.StrikeCount = 0;
                _context.SaveChanges();
            }
            TempData["Success"] = "User unbanned.";
            return returnFilter != null
                ? RedirectToAction("FilteredUsers", new { filter = returnFilter })
                : RedirectToAction("Dashboard");
        }

        public IActionResult Unban(int id)
        {
            var user = _context.Users.Find(id);
            if (user != null)
            {
                user.IsBanned = false;
                user.StrikeCount = 0;
                _context.SaveChanges();
            }
            TempData["Success"] = "User unbanned.";
            return RedirectToAction("Dashboard");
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
    }
}