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

        public override void OnActionExecuted(ActionExecutedContext context)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId != null)
            {
                // Unread messages count
                var unreadMessages = _context.Messages
                    .Count(m => m.ReceiverId == userId && !m.IsRead);

                // Pending job notifications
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