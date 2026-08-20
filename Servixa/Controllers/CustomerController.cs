using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Servixa.Models.Data;
using Servixa.Services;

namespace Servixa.Controllers
{
    public class CustomerController : BaseController
    {
        private readonly AppDbContext _context;
        private readonly ServixaEngine _engine;

        public CustomerController(AppDbContext context, ServixaEngine engine) : base(context)
        {
            _context = context;
            _engine = engine;
        }

        // Show all conversations
        public IActionResult Index()
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return RedirectToAction("Login", "Auth");

            // Get all users this person has talked to
            var conversations = _context.Messages
                .Include(m => m.Sender)
                .Include(m => m.Receiver)
                .Where(m => m.SenderId == userId || m.ReceiverId == userId)
                .ToList()
                .GroupBy(m => m.SenderId == userId ? m.ReceiverId : m.SenderId)
                .Select(g => new
                {
                    OtherUserId = g.Key,
                    OtherUser = g.First().SenderId == userId
                        ? g.First().Receiver
                        : g.First().Sender,
                    LastMessage = g.OrderByDescending(m => m.CreatedAt).First()
                })
                .ToList();

            ViewBag.Conversations = conversations;
            ViewBag.CurrentUserId = userId;
            return View();
        }

       
    }
}