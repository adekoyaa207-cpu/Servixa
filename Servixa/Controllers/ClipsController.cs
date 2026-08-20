using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Servixa.Models.Data;

namespace Servixa.Controllers
{
    public class ClipsController : BaseController
    {
        private readonly AppDbContext _context;

        public ClipsController(AppDbContext context) : base(context)
        {
            _context = context;
        }

        public IActionResult Index(int? profileUserId = null, int? scrollTo = null)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return RedirectToAction("Login", "Auth");

            IQueryable<Post> baseQuery = _context.Posts
                .Include(p => p.User)
                .Include(p => p.Likes)
                .Include(p => p.Comments)
                .Include(p => p.PostTags).ThenInclude(t => t.User)
                .Where(p => p.VideoUrl != null && p.VideoUrl != "");

            var clips = profileUserId.HasValue
                ? baseQuery.Where(p => p.UserId == profileUserId.Value)
                           .OrderByDescending(p => p.CreatedAt).ToList()
                : baseQuery.OrderByDescending(p => p.CreatedAt).ToList();

            ViewBag.CurrentUserId = userId;

            var savedIds = _context.Saves
                .Where(s => s.UserId == userId)
                .Select(s => s.PostId)
                .ToHashSet();

            ViewBag.SavedPostIds = savedIds;
            ViewBag.ScrollToClipId = scrollTo;
            ViewBag.FilteredProfileId = profileUserId;

            return View(clips);
        }
    }
}