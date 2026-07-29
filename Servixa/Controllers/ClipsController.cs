using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Servixa.Models.Data;

namespace Servixa.Controllers
{
    public class ClipsController : Controller
    {
        private readonly AppDbContext _context;

        public ClipsController(AppDbContext context)
        {
            _context = context;
        }

        public IActionResult Index()
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return RedirectToAction("Login", "Auth");

            var clips = _context.Posts
                .Include(p => p.User)
                .Include(p => p.Likes)
                .Include(p => p.Comments)
                .Include(p => p.PostTags)
                    .ThenInclude(t => t.User)
                .Where(p => p.VideoUrl != null && p.VideoUrl != "")
                .OrderByDescending(p => p.CreatedAt)
                .ToList();

            ViewBag.CurrentUserId = userId;

            var savedIds = _context.Saves
                .Where(s => s.UserId == userId)
                .Select(s => s.PostId)
                .ToHashSet();

            ViewBag.SavedPostIds = savedIds;
            return View(clips);
        }
    }
}