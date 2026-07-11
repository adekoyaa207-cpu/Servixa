using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Servixa.Models.Data;

namespace Servixa.Controllers
{
    public class BaseController : Controller
    {
        private readonly AppDbContext _context;

        public BaseController(AppDbContext context)
        {
            _context = context;
        }

        // ── Runs BEFORE the action — ban check ──
        public override void OnActionExecuting(ActionExecutingContext context)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId.HasValue)
            {
                var user = _context.Users.Find(userId.Value);
                if (user != null && user.IsBanned)
                {
                    var controllerName = (context.RouteData.Values["controller"]?.ToString() ?? "").ToLower();

                    bool isAllowed = controllerName == "wallet" ||
                                     controllerName == "auth";

                    if (!isAllowed)
                    {
                        // Block POST requests (like/comment/save etc)
                        if (HttpContext.Request.Method == "POST")
                        {
                            context.Result = new JsonResult(new { error = "Account suspended." })
                            {
                                StatusCode = 403
                            };
                            return;
                        }
                        // GET requests — let through, layout overlay handles the UI
                    }
                }
            }

            base.OnActionExecuting(context);
        }

        // ── Runs AFTER the action — unread counts ──
        public override void OnActionExecuted(ActionExecutedContext context)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId != null)
            {
                var unreadMessages = _context.Messages
                    .Count(m => m.ReceiverId == userId && !m.IsRead);

                var pendingJobs = _context.Jobs
                    .Count(j =>
                        (j.ArtisanId == userId && j.Status == Servixa.Models.Enums.JobStatus.Pending) ||
                        (j.CustomerId == userId && j.Status == Servixa.Models.Enums.JobStatus.Accepted) ||
                        (j.CustomerId == userId && j.Status == Servixa.Models.Enums.JobStatus.Cancelled));

                ViewBag.UnreadMessages = unreadMessages;
                ViewBag.PendingNotifs = pendingJobs;
            }
            base.OnActionExecuted(context);
        }
    }
}