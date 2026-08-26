using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using Servixa.Models.Data;
using System.Threading.Tasks;

namespace Servixa.Controllers
{
    public class BaseController : Controller
    {
        private readonly AppDbContext _context;

        public BaseController(AppDbContext context)
        {
            _context = context;
        }

        public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            var userId = HttpContext.Session.GetInt32("UserId");

            // ── Ban check (before the action runs) ──
            if (userId.HasValue)
            {
                var user = await _context.Users.FindAsync(userId.Value);
                if (user != null && user.IsBanned)
                {
                    var controllerName = (context.RouteData.Values["controller"]?.ToString() ?? "").ToLower();
                    bool isAllowed = controllerName == "wallet" || controllerName == "auth";

                    if (!isAllowed && HttpContext.Request.Method == "POST")
                    {
                        context.Result = new JsonResult(new { error = "Account suspended." })
                        {
                            StatusCode = 403
                        };
                        return; // short-circuits — action never runs, next() never called
                    }
                    // GET requests still fall through, same as before — layout overlay handles the UI
                }
            }

            var executedContext = await next(); // runs the actual action

            // ── Unread/notif counts — only needed when we're rendering a full page ──
            if (userId.HasValue && executedContext.Result is ViewResult)
            {
                var unreadMessages = await _context.Messages
                    .CountAsync(m => m.ReceiverId == userId && !m.IsRead);

                var pendingJobs = await _context.Jobs
                    .CountAsync(j =>
                        (j.ArtisanId == userId && j.Status == Servixa.Models.Enums.JobStatus.Pending) ||
                        (j.CustomerId == userId && j.Status == Servixa.Models.Enums.JobStatus.Accepted) ||
                        (j.CustomerId == userId && j.Status == Servixa.Models.Enums.JobStatus.Cancelled));

                ViewBag.UnreadMessages = unreadMessages;
                ViewBag.PendingNotifs = pendingJobs;
            }
        }
    }
}