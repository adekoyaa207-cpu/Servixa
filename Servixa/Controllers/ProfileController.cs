using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Servixa.Models.Data;
using Servixa.Services;
using static System.Runtime.InteropServices.JavaScript.JSType;

namespace Servixa.Controllers
{
    public class ProfileController : BaseController
    {
        private readonly AppDbContext _context;
        private readonly ServixaEngine _engine;

        public ProfileController(AppDbContext context, ServixaEngine engine) : base(context)
        {
            _context = context;
            _engine = engine;
        }

        public IActionResult Index()
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return RedirectToAction("Login", "Auth");

            var user = _context.Users.Find(userId);
            if (user == null) return RedirectToAction("Login", "Auth");

            var posts = _context.Posts
                .Where(p => p.UserId == userId)
                .OrderByDescending(p => p.CreatedAt)
                .ToList();

            var ratings = _context.Ratings.Where(r => r.ArtisanId == userId).ToList();
            ViewBag.ArtisanRating = ratings.Any() ? Math.Round(ratings.Average(r => r.Stars), 1) : 0;
            ViewBag.RatingCount = ratings.Count;
            ViewBag.Reviews = ratings.OrderByDescending(r => r.CreatedAt).ToList();
            ViewBag.CanRate = false;
            ViewBag.TotalJobs = _context.Jobs
                .Count(j => j.CustomerId == userId || j.ArtisanId == userId);

            ViewBag.Posts = posts;
            ViewBag.IsOwnProfile = true;

            ViewBag.LikedVideos = _context.Likes
                .Where(l => l.UserId == userId)
                .Include(l => l.Post)
                .Where(l => l.Post != null)
                .Select(l => l.Post!)
                .OrderByDescending(p => p.CreatedAt)
                .ToList();

            ViewBag.SavedItems = _context.Saves
                .Where(s => s.UserId == userId)
                .Include(s => s.Post)
                .Where(s => s.Post != null)
                .Select(s => s.Post!)
                .OrderByDescending(p => p.CreatedAt)
                .ToList();

            ViewBag.TaggedItems = _context.PostTags
    .Where(t => t.UserId == userId)   // use `id` instead of `userId` in View()
    .Include(t => t.Post)
    .Where(t => t.Post != null)
    .Select(t => t.Post!)
    .OrderByDescending(p => p.CreatedAt)
    .ToList();
            ViewBag.IsAvailable = user.IsAvailable;
            return View(user);
        }

        public IActionResult View(int id)
        {
            var myId = HttpContext.Session.GetInt32("UserId");
            if (myId == null) return RedirectToAction("Login", "Auth");

            var user = _context.Users.Find(id);
            if (user == null) return NotFound();

            var services = _context.Services.Where(s => s.ArtisanId == id).ToList();
            ViewBag.Services = services;

            var posts = _context.Posts
                .Where(p => p.UserId == id)
                .OrderByDescending(p => p.CreatedAt)
                .ToList();

            ViewBag.Posts = posts;
            ViewBag.IsOwnProfile = myId == id;
            ViewBag.CurrentUserId = myId;

            var ratings = _context.Ratings.Where(r => r.ArtisanId == id).ToList();
            ViewBag.ArtisanRating = ratings.Any() ? Math.Round(ratings.Average(r => r.Stars), 1) : 0;
            ViewBag.RatingCount = ratings.Count;
            ViewBag.Reviews = ratings.OrderByDescending(r => r.CreatedAt).ToList();
            ViewBag.TotalJobs = _context.Jobs
                .Count(j => j.CustomerId == id || j.ArtisanId == id);

            // CanRate: only true if customer has a completed job with this artisan
            // and hasn't rated that job yet
            ViewBag.CanRate = _context.Jobs.Any(j =>
                j.CustomerId == myId &&
                j.ArtisanId == id &&
                j.Status == Servixa.Models.Enums.JobStatus.Completed &&
                !_context.Ratings.Any(r => r.JobId == j.Id));

            ViewBag.LikedVideos = _context.Likes
                .Where(l => l.UserId == id)
                .Include(l => l.Post)
                .Where(l => l.Post != null)
                .Select(l => l.Post!)
                .OrderByDescending(p => p.CreatedAt)
                .ToList();

            ViewBag.SavedItems = _context.Saves
                .Where(s => s.UserId == id)
                .Include(s => s.Post)
                .Where(s => s.Post != null)
                .Select(s => s.Post!)
                .OrderByDescending(p => p.CreatedAt)
                .ToList();

            ViewBag.TaggedItems = _context.PostTags
     .Where(t => t.UserId == id)   
     .Include(t => t.Post)
     .Where(t => t.Post != null)
     .Select(t => t.Post!)
     .OrderByDescending(p => p.CreatedAt)
     .ToList();

            return View("Index", user);
        }

        public IActionResult Search(string id)
        {
            var user = _context.Users
                .FirstOrDefault(u => u.Username.ToLower() == id.ToLower());

            if (user == null)
                return RedirectToAction("Index", "Home");

            return RedirectToAction("View", new { id = user.Id });
        }

        [HttpPost]
        public async Task<IActionResult> UploadAvatar(IFormFile avatar)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return RedirectToAction("Login", "Auth");

            var user = _context.Users.Find(userId);
            if (user == null) return NotFound();

            if (avatar != null && avatar.Length > 0)
            {
                var fileName = Guid.NewGuid() + Path.GetExtension(avatar.FileName);
                var savePath = Path.Combine("wwwroot/images/avatars", fileName);
                Directory.CreateDirectory("wwwroot/images/avatars");

                using var stream = new FileStream(savePath, FileMode.Create);
                await avatar.CopyToAsync(stream);

                user.ProfileImageUrl = "/images/avatars/" + fileName;
                _context.SaveChanges();
            }

            return RedirectToAction("Index");
        }


        public IActionResult Edit()
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return RedirectToAction("Login", "Auth");
            var user = _context.Users.Find(userId);
            if (user == null) return RedirectToAction("Login", "Auth");
            // Add this line to get saved artisans (for customers only)
            if (user.Role == "Customer")
            {
                var savedArtisans = _context.ArtisanContacts
     .Where(ac => ac.CustomerId == userId.Value)
     .Include(ac => ac.Artisan)
     .OrderByDescending(ac => ac.IsPinned)
     .ToList();

                ViewBag.SavedArtisans = savedArtisans.Select(ac => ac.Artisan).ToList();
                ViewBag.PinnedArtisanIds = savedArtisans
                    .Where(ac => ac.IsPinned)
                    .Select(ac => ac.ArtisanId)
                    .ToList();
            }
            return View(user);
        }

        [HttpPost]
        public IActionResult Edit(string name, string email, string bio,
     string gender, string phone, string website,
     string state, string lga, string area, string skill,
     string username, bool isPrivate = false)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return RedirectToAction("Login", "Auth");
            var user = _context.Users.Find(userId);
            if (user == null) return RedirectToAction("Login", "Auth");

            user.Name = name;
            user.Email = email;
            // Username — must be unique
            if (!string.IsNullOrWhiteSpace(username))
            {
                var clean = username.ToLower().Trim().Replace(" ", "");
                var taken = _context.Users.Any(u => u.Username == clean && u.Id != user.Id);
                if (taken)
                {
                    TempData["Error"] = "That username is already taken. Please choose another.";
                    return RedirectToAction("Edit");
                }
                user.Username = clean;
            }
            user.Bio = bio ?? "";
            user.Gender = gender ?? "";
            user.Phone = phone ?? "";
            user.Website = website ?? "";
            user.State = state ?? "";
            user.LGA = lga ?? "";
            user.Area = area ?? "";
            user.Skill = skill ?? "";
            user.IsPrivate = isPrivate;

            _context.SaveChanges();
            HttpContext.Session.SetString("UserName", user.Name);
            TempData["Success"] = "Profile updated!";
            return RedirectToAction("Index");
        }

        [HttpPost]
        public IActionResult RateArtisan(int artisanId, int stars, string review)
        {
            var myId = HttpContext.Session.GetInt32("UserId");
            if (myId == null) return RedirectToAction("Login", "Auth");

            if (stars < 1 || stars > 5)
            {
                TempData["Error"] = "Please select a star rating.";
                return RedirectToAction("View", new { id = artisanId });
            }

            var job = _context.Jobs.FirstOrDefault(j =>
                j.CustomerId == myId &&
                j.ArtisanId == artisanId &&
                j.Status == Servixa.Models.Enums.JobStatus.Completed &&
                !_context.Ratings.Any(r => r.JobId == j.Id));

            if (job == null)
            {
                TempData["Error"] = "You can only rate after a completed job.";
                return RedirectToAction("View", new { id = artisanId });
            }

            _context.Ratings.Add(new Rating
            {
                JobId = job.Id,
                ArtisanId = artisanId,
                CustomerId = myId.Value,
                Stars = stars,
                Review = review ?? "",
                CreatedAt = DateTime.UtcNow
            });

            var artisan = _context.Users.Find(artisanId);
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
            }

            _context.SaveChanges();

            // Notify artisan of the rating
            var customer = _context.Users.Find(myId);
            var starStr = new string('★', stars) + new string('☆', 5 - stars);
            int trustChange = stars switch { 5 => 10, 4 => 5, 3 => 0, 2 => -3, 1 => -5, _ => 0 };
            string trustText = trustChange > 0 ? $"+{trustChange}" : trustChange.ToString();
            _engine.AddNotification(artisanId, "⭐",
                $"{customer?.Name ?? "A customer"} rated you {starStr}. Trust score {trustText}.",
                "/Profile/Index", "rating");

            TempData["Success"] = "Rating submitted!";
            return RedirectToAction("View", new { id = artisanId });
        }

        [HttpPost]
        public IActionResult ToggleAvailability()
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return RedirectToAction("Login", "Auth");
            var user = _context.Users.Find(userId.Value);
            if (user == null) return NotFound();
            user.IsAvailable = !user.IsAvailable;
            _context.SaveChanges();
            return RedirectToAction("Index");
        }
    }
}