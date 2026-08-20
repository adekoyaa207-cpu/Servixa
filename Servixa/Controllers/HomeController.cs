using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Servixa.Models.Data;

namespace Servixa.Controllers
{
    public class HomeController : BaseController
    {
        private readonly AppDbContext _context;

        public HomeController(AppDbContext context) : base(context)
        {
            _context = context;
        }

        public IActionResult Index(string? source = null, int? profileUserId = null, int? scrollTo = null)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return RedirectToAction("Login", "Auth");

            IQueryable<Post> baseQuery = _context.Posts
                .Include(p => p.User)
                .Include(p => p.Likes)
                .Include(p => p.PostTags).ThenInclude(t => t.User)
                .Include(p => p.Comments).ThenInclude(c => c.User)
                .Include(p => p.Comments).ThenInclude(c => c.Likes)
                .Include(p => p.Comments).ThenInclude(c => c.Replies).ThenInclude(r => r.User)
                .Include(p => p.Comments).ThenInclude(c => c.Replies).ThenInclude(r => r.Likes);

            List<Post> posts;

            switch (source)
            {
                case "liked":
                    var likedByUser = profileUserId ?? userId.Value;
                    var likedIds = _context.Likes
                        .Where(l => l.UserId == likedByUser)
                        .OrderByDescending(l => l.Id)
                        .Select(l => l.PostId)
                        .ToList();
                    var likedLookup = baseQuery.Where(p => likedIds.Contains(p.Id)).ToList();
                    posts = likedIds.Select(id => likedLookup.FirstOrDefault(p => p.Id == id))
                                     .Where(p => p != null).Select(p => p!).ToList();
                    break;

                case "saved":
                    var savedByUser = profileUserId ?? userId.Value;
                    var savedPostIds = _context.Saves
                        .Where(s => s.UserId == savedByUser)
                        .OrderByDescending(s => s.Id)
                        .Select(s => s.PostId)
                        .ToList();
                    var savedLookup = baseQuery.Where(p => savedPostIds.Contains(p.Id)).ToList();
                    posts = savedPostIds.Select(id => savedLookup.FirstOrDefault(p => p.Id == id))
                                         .Where(p => p != null).Select(p => p!).ToList();
                    break;

                case "tagged":
                    var taggedUser = profileUserId ?? userId.Value;
                    var taggedIds = _context.PostTags
                        .Where(t => t.UserId == taggedUser)
                        .OrderByDescending(t => t.Id)
                        .Select(t => t.PostId)
                        .ToList();
                    var taggedLookup = baseQuery.Where(p => taggedIds.Contains(p.Id)).ToList();
                    posts = taggedIds.Select(id => taggedLookup.FirstOrDefault(p => p.Id == id))
                                      .Where(p => p != null).Select(p => p!).ToList();
                    break;

                case "profile":
                    var profileUser = profileUserId ?? userId.Value;
                    posts = baseQuery.Where(p => p.UserId == profileUser)
                                      .OrderByDescending(p => p.CreatedAt).ToList();
                    break;

                default:
                    posts = baseQuery.OrderByDescending(p => p.CreatedAt).ToList();
                    break;
            }

            ViewBag.CurrentUserId = userId;
            var savedIds = _context.Saves
                .Where(s => s.UserId == userId)
                .Select(s => s.PostId)
                .ToHashSet();

            ViewBag.SavedPostIds = savedIds;
            ViewBag.ScrollToPostId = scrollTo;
            ViewBag.FilterSource = source;

            return View(posts);
        }
    }
}