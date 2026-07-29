using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Servixa.Models.Data;

namespace Servixa.Controllers
{
    public class HomeController : Controller
    {
        private readonly AppDbContext _context;

        public HomeController(AppDbContext context)
        {
            _context = context;
        }

        public IActionResult Index()
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return RedirectToAction("Login", "Auth");

            var posts = _context.Posts
                .Include(p => p.User)
                .Include(p => p.Likes)
                .Include(p => p.PostTags)
                    .ThenInclude(t => t.User)
                .Include(p => p.Comments)
                    .ThenInclude(c => c.User)
                .Include(p => p.Comments)
                    .ThenInclude(c => c.Likes)
                .Include(p => p.Comments)
                    .ThenInclude(c => c.Replies)
                        .ThenInclude(r => r.User)
                .Include(p => p.Comments)
                    .ThenInclude(c => c.Replies)
                        .ThenInclude(r => r.Likes)
                .OrderByDescending(p => p.CreatedAt)
                .ToList();

            ViewBag.CurrentUserId = userId;
            var savedIds = _context.Saves
                .Where(s => s.UserId == userId)
                .Select(s => s.PostId)
                .ToHashSet();

            ViewBag.SavedPostIds = savedIds;
            return View(posts);
        }
    }
}