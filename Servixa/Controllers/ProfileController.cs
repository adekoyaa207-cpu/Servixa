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
        private readonly EmailService _emailService;

        public ProfileController(AppDbContext context, ServixaEngine engine, EmailService emailService) : base(context)
        {
            _context = context;
            _engine = engine;
            _emailService = emailService;
        }

        public IActionResult Index()
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return RedirectToAction("Login", "Auth");

            var user = _context.Users.Find(userId);
            if (user == null) return RedirectToAction("Login", "Auth");

            var posts = _context.Posts
                .AsNoTracking()
                .Where(p => p.UserId == userId)
                .OrderByDescending(p => p.CreatedAt)
                .ToList();

            var ratingsQuery = _context.Ratings.AsNoTracking().Where(r => r.ArtisanId == userId);
            ViewBag.ArtisanRating = ratingsQuery.Any() ? Math.Round(ratingsQuery.Average(r => r.Stars), 1) : 0;
            ViewBag.RatingCount = ratingsQuery.Count();
            ViewBag.Reviews = ratingsQuery.OrderByDescending(r => r.CreatedAt).ToList();
            ViewBag.CanRate = false;
            ViewBag.TotalJobs = _context.Jobs
                .Count(j => j.CustomerId == userId || j.ArtisanId == userId);

            ViewBag.Posts = posts;
            ViewBag.IsOwnProfile = true;

            ViewBag.LikedVideos = _context.Likes
                .AsNoTracking()
                .Where(l => l.UserId == userId)
                .Include(l => l.Post)
                .Where(l => l.Post != null)
                .Select(l => l.Post!)
                .OrderByDescending(p => p.CreatedAt)
                .ToList();

            ViewBag.SavedItems = _context.Saves
                .AsNoTracking()
                .Where(s => s.UserId == userId)
                .Include(s => s.Post)
                .Where(s => s.Post != null)
                .Select(s => s.Post!)
                .OrderByDescending(p => p.CreatedAt)
                .ToList();

            ViewBag.TaggedItems = _context.PostTags
                .AsNoTracking()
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

            var services = _context.Services.AsNoTracking().Where(s => s.ArtisanId == id).ToList();
            ViewBag.Services = services;

            var posts = _context.Posts
                .AsNoTracking()
                .Where(p => p.UserId == id)
                .OrderByDescending(p => p.CreatedAt)
                .ToList();

            ViewBag.Posts = posts;
            ViewBag.IsOwnProfile = myId == id;
            ViewBag.CurrentUserId = myId;

            var ratingsQuery = _context.Ratings.AsNoTracking().Where(r => r.ArtisanId == id);
            ViewBag.ArtisanRating = ratingsQuery.Any() ? Math.Round(ratingsQuery.Average(r => r.Stars), 1) : 0;
            ViewBag.RatingCount = ratingsQuery.Count();
            ViewBag.Reviews = ratingsQuery.OrderByDescending(r => r.CreatedAt).ToList();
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
                .AsNoTracking()
                .Where(l => l.UserId == id)
                .Include(l => l.Post)
                .Where(l => l.Post != null)
                .Select(l => l.Post!)
                .OrderByDescending(p => p.CreatedAt)
                .ToList();

            ViewBag.SavedItems = _context.Saves
                .AsNoTracking()
                .Where(s => s.UserId == id)
                .Include(s => s.Post)
                .Where(s => s.Post != null)
                .Select(s => s.Post!)
                .OrderByDescending(p => p.CreatedAt)
                .ToList();

            ViewBag.TaggedItems = _context.PostTags
                .AsNoTracking()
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

        // ── EDIT PROFILE (email removed from here — it now goes through OTP flow) ──
        [HttpPost]
        public IActionResult Edit(string name, string bio,
            string gender, string phone, string website,
            string state, string lga, string area, string skill,
            string username, bool isPrivate = false)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return RedirectToAction("Login", "Auth");
            var user = _context.Users.Find(userId);
            if (user == null) return RedirectToAction("Login", "Auth");

            user.Name = name;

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

        // ═══════════════════════════════════════════
        // EMAIL CHANGE (OTP sent to the NEW email)
        // ═══════════════════════════════════════════

        [HttpPost]
        public async Task<IActionResult> RequestEmailChange(string newEmail)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return RedirectToAction("Login", "Auth");
            var user = _context.Users.Find(userId);
            if (user == null) return RedirectToAction("Login", "Auth");

            var normalized = newEmail?.Trim().ToLower();
            TempData["ActiveTab"] = "edit";

            if (string.IsNullOrWhiteSpace(normalized))
            {
                TempData["EmailError"] = "Please enter a valid email address.";
                return RedirectToAction("Edit");
            }

            if (normalized == user.Email.ToLower())
            {
                TempData["EmailError"] = "That's already your current email.";
                return RedirectToAction("Edit");
            }

            if (_context.Users.Any(u => u.Email.ToLower() == normalized && u.Id != user.Id))
            {
                TempData["EmailError"] = "That email is already in use by another account.";
                return RedirectToAction("Edit");
            }

            var otp = new Random().Next(100000, 999999).ToString();
            HttpContext.Session.SetString("EmailChangeNew", normalized);
            HttpContext.Session.SetString("EmailChangeOtp", otp);
            HttpContext.Session.SetString("EmailChangeOtpExpiry", DateTime.Now.AddMinutes(10).ToString("o"));

            try
            {
                await _emailService.SendOtpAsync(normalized, otp);
            }
            catch (Exception)
            {
                TempData["EmailError"] = "Could not send verification code. Please check the email address and try again.";
                return RedirectToAction("Edit");
            }

            return RedirectToAction("VerifyEmailChangeOtp");
        }

        [HttpGet]
        public IActionResult VerifyEmailChangeOtp()
        {
            var pendingEmail = HttpContext.Session.GetString("EmailChangeNew");
            if (pendingEmail == null) return RedirectToAction("Edit");

            ViewBag.NewEmail = pendingEmail;
            return View();
        }

        [HttpPost]
        public IActionResult VerifyEmailChangeOtp(string otp)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return RedirectToAction("Login", "Auth");

            var pendingEmail = HttpContext.Session.GetString("EmailChangeNew");
            var pendingOtp = HttpContext.Session.GetString("EmailChangeOtp");
            var expiryStr = HttpContext.Session.GetString("EmailChangeOtpExpiry");

            TempData["ActiveTab"] = "edit";

            if (pendingEmail == null || pendingOtp == null || expiryStr == null)
            {
                TempData["EmailError"] = "Your session expired. Please try again.";
                return RedirectToAction("Edit");
            }

            var expiry = DateTime.Parse(expiryStr);
            if (DateTime.Now > expiry)
            {
                TempData["EmailError"] = "This code has expired. Please request a new one.";
                ClearEmailChangeSession();
                return RedirectToAction("Edit");
            }

            if (otp?.Trim() != pendingOtp)
            {
                ViewBag.Error = "Incorrect code. Please try again.";
                ViewBag.NewEmail = pendingEmail;
                return View();
            }

            var user = _context.Users.Find(userId);
            if (user == null) return RedirectToAction("Login", "Auth");

            // Re-check uniqueness in case it was taken while OTP was pending
            if (_context.Users.Any(u => u.Email.ToLower() == pendingEmail && u.Id != user.Id))
            {
                ClearEmailChangeSession();
                TempData["EmailError"] = "That email was just taken by another account. Please try a different one.";
                return RedirectToAction("Edit");
            }

            user.Email = pendingEmail;
            _context.SaveChanges();
            ClearEmailChangeSession();

            TempData["EmailSuccess"] = "Your email has been updated!";
            return RedirectToAction("Edit");
        }

        [HttpPost]
        public async Task<IActionResult> ResendEmailChangeOtp()
        {
            var pendingEmail = HttpContext.Session.GetString("EmailChangeNew");
            if (pendingEmail == null) return RedirectToAction("Edit");

            var otp = new Random().Next(100000, 999999).ToString();
            HttpContext.Session.SetString("EmailChangeOtp", otp);
            HttpContext.Session.SetString("EmailChangeOtpExpiry", DateTime.Now.AddMinutes(10).ToString("o"));

            try
            {
                await _emailService.SendOtpAsync(pendingEmail, otp);
                TempData["Info"] = "A new code has been sent.";
            }
            catch (Exception)
            {
                TempData["Error"] = "Could not resend code.";
            }

            return RedirectToAction("VerifyEmailChangeOtp");
        }

        private void ClearEmailChangeSession()
        {
            HttpContext.Session.Remove("EmailChangeNew");
            HttpContext.Session.Remove("EmailChangeOtp");
            HttpContext.Session.Remove("EmailChangeOtpExpiry");
        }

        // ═══════════════════════════════════════════
        // PASSWORD CHANGE (verify current pw, 5-attempt lockout,
        // OTP sent to REGISTERED email before applying)
        // ═══════════════════════════════════════════

        [HttpPost]
        public async Task<IActionResult> ChangePassword(string currentPassword, string newPassword, string confirmPassword)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return RedirectToAction("Login", "Auth");
            var user = _context.Users.Find(userId);
            if (user == null) return RedirectToAction("Login", "Auth");

            TempData["ActiveTab"] = "password";

            int failCount = HttpContext.Session.GetInt32("PwdFailCount") ?? 0;

            if (failCount >= 5)
            {
                TempData["PasswordError"] = "Too many incorrect attempts. Please reset your password instead.";
                TempData["ShowForgotPassword"] = true;
                return RedirectToAction("Edit");
            }

            bool currentOk;
            if (user.Password.StartsWith("$2"))
            {
                currentOk = BCrypt.Net.BCrypt.Verify(currentPassword ?? "", user.Password);
            }
            else
            {
                currentOk = currentPassword == user.Password;
            }

            if (!currentOk)
            {
                failCount++;
                HttpContext.Session.SetInt32("PwdFailCount", failCount);

                if (failCount >= 5)
                {
                    TempData["PasswordError"] = "Too many incorrect attempts. Please reset your password instead.";
                    TempData["ShowForgotPassword"] = true;
                }
                else
                {
                    TempData["PasswordError"] = $"Current password is incorrect. ({5 - failCount} attempt(s) left)";
                }
                return RedirectToAction("Edit");
            }

            if (string.IsNullOrWhiteSpace(newPassword) || newPassword != confirmPassword)
            {
                TempData["PasswordError"] = "New passwords do not match.";
                return RedirectToAction("Edit");
            }

            HttpContext.Session.Remove("PwdFailCount");

            var otp = new Random().Next(100000, 999999).ToString();
            HttpContext.Session.SetString("PwdChangeNew", newPassword); // still plain in session temporarily — hashed on final save below
            HttpContext.Session.SetString("PwdChangeOtp", otp);
            HttpContext.Session.SetString("PwdChangeOtpExpiry", DateTime.Now.AddMinutes(10).ToString("o"));

            try
            {
                await _emailService.SendOtpAsync(user.Email, otp);
            }
            catch (Exception)
            {
                TempData["PasswordError"] = "Could not send verification code. Please try again.";
                return RedirectToAction("Edit");
            }

            return RedirectToAction("VerifyPasswordChangeOtp");
        }

        [HttpGet]
        public IActionResult VerifyPasswordChangeOtp()
        {
            var pending = HttpContext.Session.GetString("PwdChangeNew");
            if (pending == null) return RedirectToAction("Edit");

            return View();
        }

        [HttpPost]
        public IActionResult VerifyPasswordChangeOtp(string otp)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return RedirectToAction("Login", "Auth");

            var pendingPassword = HttpContext.Session.GetString("PwdChangeNew");
            var pendingOtp = HttpContext.Session.GetString("PwdChangeOtp");
            var expiryStr = HttpContext.Session.GetString("PwdChangeOtpExpiry");

            TempData["ActiveTab"] = "password";

            if (pendingPassword == null || pendingOtp == null || expiryStr == null)
            {
                TempData["PasswordError"] = "Your session expired. Please try again.";
                return RedirectToAction("Edit");
            }

            var expiry = DateTime.Parse(expiryStr);
            if (DateTime.Now > expiry)
            {
                TempData["PasswordError"] = "This code has expired. Please request a new one.";
                ClearPasswordChangeSession();
                return RedirectToAction("Edit");
            }

            if (otp?.Trim() != pendingOtp)
            {
                ViewBag.Error = "Incorrect code. Please try again.";
                return View();
            }

            var user = _context.Users.Find(userId);
            if (user == null) return RedirectToAction("Login", "Auth");

            user.Password = BCrypt.Net.BCrypt.HashPassword(pendingPassword);
            _context.SaveChanges();
            ClearPasswordChangeSession();

            TempData["PasswordSuccess"] = "Your password has been changed!";
            return RedirectToAction("Edit");
        }

        [HttpPost]
        public async Task<IActionResult> ResendPasswordChangeOtp()
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return RedirectToAction("Login", "Auth");
            var user = _context.Users.Find(userId);
            if (user == null) return RedirectToAction("Login", "Auth");

            var pending = HttpContext.Session.GetString("PwdChangeNew");
            if (pending == null) return RedirectToAction("Edit");

            var otp = new Random().Next(100000, 999999).ToString();
            HttpContext.Session.SetString("PwdChangeOtp", otp);
            HttpContext.Session.SetString("PwdChangeOtpExpiry", DateTime.Now.AddMinutes(10).ToString("o"));

            try
            {
                await _emailService.SendOtpAsync(user.Email, otp);
                TempData["Info"] = "A new code has been sent.";
            }
            catch (Exception)
            {
                TempData["Error"] = "Could not resend code.";
            }

            return RedirectToAction("VerifyPasswordChangeOtp");
        }

        private void ClearPasswordChangeSession()
        {
            HttpContext.Session.Remove("PwdChangeNew");
            HttpContext.Session.Remove("PwdChangeOtp");
            HttpContext.Session.Remove("PwdChangeOtpExpiry");
        }
    }
}