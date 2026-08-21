using Microsoft.AspNetCore.Mvc;
using MimeKit;
using Servixa.Models.Data;
using Servixa.Services;
namespace Servixa.Controllers

{

    public class AuthController : BaseController
    {

        private readonly AppDbContext _context;
        private readonly ServixaEngine _engine;
        private readonly EmailService _emailService;

        public AuthController(AppDbContext context, ServixaEngine engine, EmailService emailService) : base(context)
        {
            _context = context;
            _engine = engine;
            _emailService = emailService;
        }
        public IActionResult Login()
        {
            return View();
        }


        [HttpPost]
        public IActionResult Login(string email, string password, double? lat, double? lng, string? locationName)
        {
            var user = _context.Users.FirstOrDefault(u => u.Email == email || u.Username == email);

            bool passwordOk = false;
            if (user != null)
            {
                // New-style: hashed password
                if (user.Password.StartsWith("$2"))
                {
                    passwordOk = BCrypt.Net.BCrypt.Verify(password, user.Password);
                }
                else
                {
                    // Legacy: plain-text password from before hashing was added.
                    // If it matches, upgrade it to a hash right now.
                    passwordOk = user.Password == password;
                    if (passwordOk)
                    {
                        user.Password = BCrypt.Net.BCrypt.HashPassword(password);
                        _context.SaveChanges();
                    }
                }
            }

            if (user == null || !passwordOk)
            {
                ViewBag.Error = "The login information you entered is incorrect.";
                return View();
            }

            // ... rest of your existing Login logic unchanged
        

        // ✅ login success
        HttpContext.Session.SetString("UserName", user.Name);
            HttpContext.Session.SetString("UserRole", user.Role);
            HttpContext.Session.SetInt32("UserId", user.Id);

            // Quietly refresh saved location if the browser provided fresh coordinates
            if (lat.HasValue && lng.HasValue)
            {
                user.Latitude = lat;
                user.Longitude = lng;
                if (!string.IsNullOrWhiteSpace(locationName))
                    user.LocationName = locationName;
                _context.SaveChanges();
            }

            if (user.IsBanned)
                return RedirectToAction("Appeal", "Auth");

            if (user.Role == "Admin")
                return RedirectToAction("Dashboard", "Admin");

            if (user.Role == "Customer")
                return RedirectToAction("Index", "Home");

            if (user.Role == "Artisan")
                return RedirectToAction("Index", "Home");

            return RedirectToAction("Login");
        }
        public IActionResult Logout()
        {
            HttpContext.Session.Clear();
            return RedirectToAction("Login", "Auth");
        }

        [HttpGet]
        public IActionResult Register()
        {
            return View();
        }
        [HttpPost]
        public async Task<IActionResult> Register(string name, string username, string email, string password, string role,
      string? skill, string? state, string? lga, string? area, double? lat, double? lng, string? locationName)
        {
            // Keep submitted values so the form doesn't clear on error
            ViewBag.Name = name;
            ViewBag.Username = username;
            ViewBag.Email = email;
            ViewBag.Role = role ?? "Customer";
            ViewBag.Skill = skill;
            ViewBag.State = state;
            ViewBag.Lga = lga;
            ViewBag.Area = area;

            // Validate required common fields
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(username) ||
                string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
            {
                ViewBag.Error = "You are yet to complete your information.";
                return View();
            }

            // Validate artisan-only required fields
            if (role == "Artisan" &&
                (string.IsNullOrWhiteSpace(skill) || string.IsNullOrWhiteSpace(state) ||
                 string.IsNullOrWhiteSpace(lga) || string.IsNullOrWhiteSpace(area)))
            {
                ViewBag.Error = "You are yet to complete your information.";
                return View();
            }

            // Check if email already exists
            if (_context.Users.Any(u => u.Email == email))
            {
                ViewBag.Error = "An account with this email already exists.";
                return View();
            }

            // Check if username already exists
            if (_context.Users.Any(u => u.Username == username))
            {
                ViewBag.Error = "This username is already taken.";
                return View();
            }

            // Stash all the registration form data in session (account not created yet)
            HttpContext.Session.SetString("RegName", name);
            HttpContext.Session.SetString("RegUsername", username);
            HttpContext.Session.SetString("RegEmail", email);
            HttpContext.Session.SetString("RegPassword", password);
            HttpContext.Session.SetString("RegRole", role ?? "Customer");
            HttpContext.Session.SetString("RegSkill", skill ?? "");
            HttpContext.Session.SetString("RegState", state ?? "");
            HttpContext.Session.SetString("RegLga", lga ?? "");
            HttpContext.Session.SetString("RegArea", area ?? "");
            if (lat.HasValue) HttpContext.Session.SetString("RegLat", lat.Value.ToString());
            if (lng.HasValue) HttpContext.Session.SetString("RegLng", lng.Value.ToString());
            if (!string.IsNullOrWhiteSpace(locationName)) HttpContext.Session.SetString("RegLocationName", locationName);

            // Generate OTP
            var otp = new Random().Next(100000, 999999).ToString();
            HttpContext.Session.SetString("RegOtp", otp);
            HttpContext.Session.SetString("RegOtpExpiry", DateTime.Now.AddMinutes(10).ToString("o"));

            try
            {
                await _emailService.SendOtpAsync(email, otp);
            }
            catch (Exception)
            {
                ViewBag.Error = "Could not send verification code. Please check the email address and try again.";
                return View();
            }

            return RedirectToAction("VerifyRegisterOtp");
        }

        [HttpGet]
        public IActionResult VerifyRegisterOtp()
        {
            var email = HttpContext.Session.GetString("RegEmail");
            if (email == null) return RedirectToAction("Register");

            ViewBag.Email = email;
            return View();
        }

        [HttpPost]
        public IActionResult VerifyRegisterOtp(string otp)
        {
            var pendingOtp = HttpContext.Session.GetString("RegOtp");
            var expiryStr = HttpContext.Session.GetString("RegOtpExpiry");
            var email = HttpContext.Session.GetString("RegEmail");

            if (pendingOtp == null || expiryStr == null || email == null)
            {
                ViewBag.Error = "Your session expired. Please register again.";
                return RedirectToAction("Register");
            }

            var expiry = DateTime.Parse(expiryStr);
            if (DateTime.Now > expiry)
            {
                ViewBag.Error = "This code has expired. Please register again.";
                ClearPendingRegSession();
                return RedirectToAction("Register");
            }

            if (otp != pendingOtp)
            {
                ViewBag.Error = "Incorrect code. Please try again.";
                ViewBag.Email = email;
                return View();
            }

            // ✅ OTP correct — now actually create the account
            // Double-check email/username weren't taken while OTP was pending
            var name = HttpContext.Session.GetString("RegName") ?? "";
            var username = HttpContext.Session.GetString("RegUsername") ?? "";
            var password = HttpContext.Session.GetString("RegPassword") ?? "";
            var role = HttpContext.Session.GetString("RegRole") ?? "Customer";
            var skill = HttpContext.Session.GetString("RegSkill") ?? "";
            var state = HttpContext.Session.GetString("RegState") ?? "";
            var lga = HttpContext.Session.GetString("RegLga") ?? "";
            var area = HttpContext.Session.GetString("RegArea") ?? "";
            var latStr = HttpContext.Session.GetString("RegLat");
            var lngStr = HttpContext.Session.GetString("RegLng");
            var locationName = HttpContext.Session.GetString("RegLocationName") ?? "";

            if (_context.Users.Any(u => u.Email == email))
            {
                ClearPendingRegSession();
                ViewBag.Error = "An account with this email was already created.";
                return RedirectToAction("Register");
            }
            if (_context.Users.Any(u => u.Username == username))
            {
                ClearPendingRegSession();
                ViewBag.Error = "This username was just taken. Please register again.";
                return RedirectToAction("Register");
            }

            var user = new User
            {
                Name = name,
                Username = username,
                Email = email,
                Password = BCrypt.Net.BCrypt.HashPassword(password),
                Role = role,
                Skill = skill,
                State = state,
                LGA = lga,
                Area = area,
                Latitude = latStr != null ? double.Parse(latStr) : (double?)null,
                Longitude = lngStr != null ? double.Parse(lngStr) : (double?)null,
                LocationName = locationName
            };

            _context.Users.Add(user);
            _context.SaveChanges();

            ClearPendingRegSession();

            HttpContext.Session.SetInt32("UserId", user.Id);
            HttpContext.Session.SetString("UserName", user.Name);
            HttpContext.Session.SetString("UserRole", user.Role);

            return RedirectToAction("Index", "Home");
        }

        [HttpPost]
        public async Task<IActionResult> ResendRegisterOtp()
        {
            var email = HttpContext.Session.GetString("RegEmail");
            if (email == null) return RedirectToAction("Register");

            var otp = new Random().Next(100000, 999999).ToString();
            HttpContext.Session.SetString("RegOtp", otp);
            HttpContext.Session.SetString("RegOtpExpiry", DateTime.Now.AddMinutes(10).ToString("o"));

            try
            {
                await _emailService.SendOtpAsync(email, otp);
                TempData["Info"] = "A new code has been sent to your email.";
            }
            catch (Exception)
            {
                TempData["Error"] = "Could not resend code. Please try again.";
            }

            return RedirectToAction("VerifyRegisterOtp");
        }

        private void ClearPendingRegSession()
        {
            HttpContext.Session.Remove("RegName");
            HttpContext.Session.Remove("RegUsername");
            HttpContext.Session.Remove("RegEmail");
            HttpContext.Session.Remove("RegPassword");
            HttpContext.Session.Remove("RegRole");
            HttpContext.Session.Remove("RegSkill");
            HttpContext.Session.Remove("RegState");
            HttpContext.Session.Remove("RegLga");
            HttpContext.Session.Remove("RegArea");
            HttpContext.Session.Remove("RegLat");
            HttpContext.Session.Remove("RegLng");
            HttpContext.Session.Remove("RegLocationName");
            HttpContext.Session.Remove("RegOtp");
            HttpContext.Session.Remove("RegOtpExpiry");
        }

        [HttpGet]
        public IActionResult ForgotPassword()
        {
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> ForgotPassword(string email)
        {
            var normalizedEmail = email?.Trim().ToLower();
            var user = _context.Users.FirstOrDefault(u => u.Email.ToLower() == normalizedEmail);

            if (user == null)
            {
                ViewBag.Error = "No account found with this email.";
                return View();
            }

            var otp = new Random().Next(100000, 999999).ToString();
            HttpContext.Session.SetString("ResetEmail", user.Email);
            HttpContext.Session.SetString("ResetOtp", otp);
            HttpContext.Session.SetString("ResetOtpExpiry", DateTime.Now.AddMinutes(10).ToString("o"));

            try
            {
                await _emailService.SendOtpAsync(user.Email, otp);
            }
            catch (Exception)
            {
                ViewBag.Error = "Could not send code. Please try again.";
                return View();
            }

            return RedirectToAction("ResetPassword");
        }

        [HttpGet]
        public IActionResult ResetPassword()
        {
            var email = HttpContext.Session.GetString("ResetEmail");
            if (email == null) return RedirectToAction("ForgotPassword");

            ViewBag.Email = email;
            return View();
        }

        [HttpPost]
        public IActionResult ResetPassword(string otp, string newPassword, string confirmPassword)
        {
            ViewBag.Otp = otp;
            ViewBag.NewPassword = newPassword;
            ViewBag.ConfirmPassword = confirmPassword;

            var email = HttpContext.Session.GetString("ResetEmail");
            var pendingOtp = HttpContext.Session.GetString("ResetOtp");
            var expiryStr = HttpContext.Session.GetString("ResetOtpExpiry");

            if (email == null || pendingOtp == null || expiryStr == null)
            {
                ViewBag.Error = "Your session expired. Please start again.";
                return RedirectToAction("ForgotPassword");
            }

            var expiry = DateTime.Parse(expiryStr);
            if (DateTime.Now > expiry)
            {
                ViewBag.Error = "This code has expired. Please request a new one.";
                ClearPendingResetSession();
                return RedirectToAction("ForgotPassword");
            }

            if (otp?.Trim() != pendingOtp)
            {
                ViewBag.Error = "Incorrect code. Please try again.";
                ViewBag.Email = email;
                return View();
            }

            if (string.IsNullOrWhiteSpace(newPassword) || newPassword != confirmPassword)
            {
                ViewBag.Error = "Passwords do not match. Please re-enter them.";
                ViewBag.Email = email;
                return View();
            }

            var user = _context.Users.FirstOrDefault(u => u.Email == email);
            if (user == null)
            {
                ClearPendingResetSession();
                return RedirectToAction("ForgotPassword");
            }

            user.Password = BCrypt.Net.BCrypt.HashPassword(newPassword);
            _context.SaveChanges();

            ClearPendingResetSession();

            TempData["ResetSuccess"] = "Your password has been reset. Please log in.";
            return RedirectToAction("Login");
        }

        [HttpPost]
        public async Task<IActionResult> ResendResetOtp()
        {
            var email = HttpContext.Session.GetString("ResetEmail");
            if (email == null) return RedirectToAction("ForgotPassword");

            var otp = new Random().Next(100000, 999999).ToString();
            HttpContext.Session.SetString("ResetOtp", otp);
            HttpContext.Session.SetString("ResetOtpExpiry", DateTime.Now.AddMinutes(10).ToString("o"));

            try
            {
                await _emailService.SendOtpAsync(email, otp);
                TempData["Info"] = "A new code has been sent.";
            }
            catch (Exception)
            {
                TempData["Error"] = "Could not resend code.";
            }

            return RedirectToAction("ResetPassword");
        }

        private void ClearPendingResetSession()
        {
            HttpContext.Session.Remove("ResetEmail");
            HttpContext.Session.Remove("ResetOtp");
            HttpContext.Session.Remove("ResetOtpExpiry");
        }

        [HttpGet]
        public IActionResult CheckUsername(string username, int? excludeUserId = null)
        {
            if (string.IsNullOrWhiteSpace(username))
                return Json(new { available = false, suggestions = new List<string>() });

            bool taken = _context.Users.Any(u => u.Username == username && u.Id != excludeUserId);

            var suggestions = new List<string>();
            if (taken)
            {
                var rnd = new Random();
                for (int i = 0; i < 4 && suggestions.Count < 3; i++)
                {
                    string candidate = i switch
                    {
                        0 => username + rnd.Next(10, 999),
                        1 => username + "_" + rnd.Next(1, 99),
                        2 => username + DateTime.Now.Year,
                        _ => username + "_" + rnd.Next(100, 9999)
                    };
                    if (!_context.Users.Any(u => u.Username == candidate) && !suggestions.Contains(candidate))
                        suggestions.Add(candidate);
                }
            }

            return Json(new { available = !taken, suggestions });
        }

        [HttpPost]
        public IActionResult SelectRole(string role)
        {
            if (role == "Customer")
                return RedirectToAction("Index", "Customer");

            if (role == "Artisan")
                return RedirectToAction("Index", "Artisan");

            return View();
        }

        [HttpGet]
        public IActionResult Appeal()
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            var user = userId.HasValue ? _context.Users.Find(userId.Value) : null;

            if (user == null) return RedirectToAction("Login");
            if (!user.IsBanned) return RedirectToAction("Index", "Home");

            var latestAppeal = _context.Appeals
                .Where(a => a.UserId == user.Id)
                .OrderByDescending(a => a.CreatedAt)
                .FirstOrDefault();

            string state = "form";
            if (latestAppeal != null)
            {
                if (latestAppeal.Status == "Pending") state = "pending";
                else if (latestAppeal.Status == "Denied") state = "denied";
                // "Approved" shouldn't normally reach here since IsBanned would already be false
            }

            ViewBag.AppealState = state;
            ViewBag.LatestAppeal = latestAppeal;
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> Appeal(string reason)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            var user = userId.HasValue ? _context.Users.Find(userId.Value) : null;

            if (user == null) return RedirectToAction("Login");
            if (!user.IsBanned) return RedirectToAction("Index", "Home");

            var latestAppeal = _context.Appeals
                .Where(a => a.UserId == user.Id)
                .OrderByDescending(a => a.CreatedAt)
                .FirstOrDefault();

            // Already has a pending or a final (denied) appeal — don't let them submit another
            if (latestAppeal != null && (latestAppeal.Status == "Pending" || latestAppeal.Status == "Denied"))
            {
                return RedirectToAction("Appeal");
            }

            var appeal = new Appeal
            {
                UserId = user.Id,
                Reason = reason,
                CreatedAt = DateTime.UtcNow,
                Status = "Pending"
            };
            _context.Appeals.Add(appeal);
            _context.SaveChanges();

            try
            {
                await _emailService.SendAppealAsync(user.Email, user.Name, reason);
            }
            catch
            {
                // Non-fatal — the appeal is already saved and visible to admins even if this email fails
            }

            return RedirectToAction("Appeal");
        }


    }
}