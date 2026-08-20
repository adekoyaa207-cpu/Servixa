using Microsoft.AspNetCore.Mvc;
using Servixa.Models.Data;

namespace Servixa.Controllers
{
    public class ArtisanController : BaseController
    {
        private readonly AppDbContext _context;

        public ArtisanController(AppDbContext context) : base(context)
        {
            _context = context;
        }

        public IActionResult Index()
        {
            var services = _context.Services.ToList();
            return View(services);
        }

        [HttpPost]
        public IActionResult Create(string title, string description, decimal price)
        {
            var userId = HttpContext.Session.GetInt32("UserId");

            if (userId == null)
                return RedirectToAction("Login", "Auth");

            var service = new Service
            {
                Title = title,
                Description = description,
                Price = price,
                ArtisanId = userId.Value
            };

            _context.Services.Add(service);
            _context.SaveChanges();

            return RedirectToAction("Index");
        }
        [HttpPost]
        public IActionResult Register(string name, string email, string password,
    string role, string skill, string state, string lga, string area)
        {
            if (_context.Users.Any(u => u.Email == email))
            {
                ViewBag.Error = "An account with this email already exists.";
                return View();
            }

            var user = new User
            {
                Name = name,
                Email = email,
                Password = password,
                Role = role ?? "Customer",
                Skill = skill ?? "",
                State = state ?? "",
                LGA = lga ?? "",
                Area = area ?? ""
            };

            _context.Users.Add(user);
            _context.SaveChanges();

            HttpContext.Session.SetInt32("UserId", user.Id);
            HttpContext.Session.SetString("UserName", user.Name);
            HttpContext.Session.SetString("UserRole", user.Role);

            if (user.Role == "Artisan")
                return RedirectToAction("Index", "Home");

            return RedirectToAction("Index", "Home");
        }
    }
}