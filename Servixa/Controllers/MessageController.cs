using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Servixa.Models.Data;
using Servixa.Services;

namespace Servixa.Controllers
{
    public class MessageController : Controller
    {
        private readonly AppDbContext _context;
        private readonly ServixaEngine _engine;

        public MessageController(AppDbContext context, ServixaEngine engine)
        {
            _context = context;
            _engine = engine;
        }

        public IActionResult Index()
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return RedirectToAction("Login", "Auth");

            var conversations = _context.Messages
                .Include(m => m.Sender)
                .Include(m => m.Receiver)
                .Where(m => m.SenderId == userId || m.ReceiverId == userId)
                .ToList()
                .GroupBy(m => m.SenderId == userId ? m.ReceiverId : m.SenderId)
                .Select(g =>
                {
                    var last = g.OrderByDescending(m => m.CreatedAt).First();
                    var otherUser = last.SenderId == userId ? last.Receiver : last.Sender;
                    return new
                    {
                        OtherUserId = otherUser?.Id,
                        OtherUserName = otherUser?.Name,
                        OtherUserAvatar = otherUser?.ProfileImageUrl,
                        LastMessage = last.IsFlagged ? "⚠️ Message flagged" : last.Content,
                        LastTime = last.CreatedAt
                    };
                })
                .OrderByDescending(c => c.LastTime)
                .ToList<dynamic>();

            ViewBag.Conversations = conversations;
            return View();
        }

        public IActionResult Chat(int id)
        {
            var myId = HttpContext.Session.GetInt32("UserId");
            if (myId == null) return RedirectToAction("Login", "Auth");

            var otherUser = _context.Users.Find(id);
            if (otherUser == null) return NotFound();

            var messages = _context.Messages
    .Include(m => m.ReplyTo)
    .Where(m =>
        (m.SenderId == myId && m.ReceiverId == id) ||
        (m.SenderId == id && m.ReceiverId == myId))
    .OrderBy(m => m.CreatedAt)
    .ToList();

            var unread = _context.Messages
                .Where(m => m.SenderId == id && m.ReceiverId == myId && !m.IsRead)
                .ToList();
            unread.ForEach(m => m.IsRead = true);
            _context.SaveChanges();

            var existingJob = _context.Jobs
                .Where(j =>
                    (j.ArtisanId == myId && j.CustomerId == id) ||
                    (j.ArtisanId == id && j.CustomerId == myId))
                .OrderByDescending(j => j.CreatedAt)
                .FirstOrDefault();

            ViewBag.ExistingJob = existingJob;

            var conversations = _context.Messages
                .Include(m => m.Sender)
                .Include(m => m.Receiver)
                .Where(m => m.SenderId == myId || m.ReceiverId == myId)
                .ToList()
                .GroupBy(m => m.SenderId == myId ? m.ReceiverId : m.SenderId)
                .Select(g =>
                {
                    var last = g.OrderByDescending(m => m.CreatedAt).First();
                    var otherU = last.SenderId == myId ? last.Receiver : last.Sender;
                    return new
                    {
                        OtherUserId = otherU?.Id,
                        OtherUserName = otherU?.Name,
                        OtherUserAvatar = otherU?.ProfileImageUrl,
                        LastMessage = last.IsFlagged ? "⚠️ Flagged" : last.Content,
                        LastTime = last.CreatedAt
                    };
                })
                .OrderByDescending(c => c.LastTime)
                .ToList<dynamic>();

            ViewBag.Conversations = conversations;
            ViewBag.OtherUser = otherUser;
            ViewBag.CurrentUserId = myId;
            ViewBag.CurrentUserRole = HttpContext.Session.GetString("UserRole");
            return View(messages);
        }

        [HttpPost]
        public async Task<IActionResult> Send(int receiverId, string content,
    int? replyToId, List<IFormFile>? images)
        {
            var senderId = HttpContext.Session.GetInt32("UserId");
            if (senderId == null) return RedirectToAction("Login", "Auth");

            var receiver = _context.Users.Find(receiverId);
            if (receiver != null)
            {
                if (receiver.IsBanned || receiver.IsSuspended)
                {
                    TempData["Error"] = "This account has been suspended for violating Servixa's community guidelines. You cannot message them at this time.";
                    return RedirectToAction("Chat", new { id = receiverId });
                }

                if (receiver.IsDmRestricted && receiver.DmRestrictedUntil.HasValue &&
                    DateTime.Now < receiver.DmRestrictedUntil.Value)
                {
                    var remaining = receiver.DmRestrictedUntil.Value - DateTime.Now;
                    string timeLeft = remaining.TotalHours >= 1
                        ? $"{(int)remaining.TotalHours} hour(s)"
                        : $"{(int)remaining.TotalMinutes} minute(s)";
                    TempData["Error"] = $"This artisan is temporarily restricted from receiving messages for {timeLeft} due to a community guideline violation. Please try again later.";
                    return RedirectToAction("Chat", new { id = receiverId });
                }
            }

            var sender = _context.Users.Find(senderId);
            Directory.CreateDirectory("wwwroot/images/messages");

            bool hasImages = images != null && images.Any(f => f != null && f.Length > 0);

            if (hasImages)
            {
                // Save each image as its own message
                foreach (var image in images!.Where(f => f != null && f.Length > 0))
                {
                    var isVoiceUpload = image.FileName == "voice.webm" ||
                     (image.ContentType?.Contains("audio") == true);
                    var fileName = (isVoiceUpload ? "voice-" : "") + Guid.NewGuid() + Path.GetExtension(image.FileName).ToLower();
                    var savePath = Path.Combine("wwwroot/images/messages", fileName);
                    using var stream = new FileStream(savePath, FileMode.Create);
                    await image.CopyToAsync(stream);
                    var imageUrl = "/images/messages/" + fileName;

                    var msg = new Message
                    {
                        SenderId = senderId.Value,
                        ReceiverId = receiverId,
                        Content = "",
                        ImageUrl = imageUrl,
                        ReplyToId = replyToId,
                        CreatedAt = DateTime.Now,
                        IsRead = false
                    };
                    _context.Messages.Add(msg);
                }

                // If there's also text, save it as a separate message after the images
                if (!string.IsNullOrWhiteSpace(content))
                {
                    try
                    {
                        var textMsg = _engine.SendMessage(senderId.Value, receiverId, content);
                        if (replyToId.HasValue)
                        {
                            textMsg.ReplyToId = replyToId;
                        }
                    }
                    catch (Exception ex)
                    {
                        TempData["Error"] = ex.Message;
                    }
                }

                _context.SaveChanges();

                _engine.AddNotification(receiverId, "📷",
                    $"{sender?.Name ?? "Someone"} sent you a photo",
                    $"/Message/Chat/{senderId}", "message");
            }
            else if (!string.IsNullOrWhiteSpace(content))
            {
                // Text-only message through engine (handles flagging)
                try
                {
                    var textMsg = _engine.SendMessage(senderId.Value, receiverId, content);
                    if (replyToId.HasValue)
                    {
                        textMsg.ReplyToId = replyToId;
                        _context.SaveChanges();
                    }
                }
                catch (Exception ex)
                {
                    TempData["Error"] = ex.Message;
                }
            }

            return RedirectToAction("Chat", new { id = receiverId });
        }

        [HttpPost]
        public IActionResult AcceptJob(int customerId)
        {
            var artisanId = HttpContext.Session.GetInt32("UserId");
            if (artisanId == null) return RedirectToAction("Login", "Auth");

            var job = _context.Jobs
                .FirstOrDefault(j => j.ArtisanId == artisanId &&
                                     j.CustomerId == customerId &&
                                     j.Status == Servixa.Models.Enums.JobStatus.Pending);

            if (job != null)
            {
                job.Status = Servixa.Models.Enums.JobStatus.Accepted;
                _context.SaveChanges();
            }

            var artisan = _context.Users.Find(artisanId);

            // Notify customer via notification system
            _engine.AddNotification(customerId, "✅",
                $"{artisan?.Name ?? "Your artisan"} accepted your booking request. They will set a price shortly.",
              $"/Message/Chat/{artisanId}", "job");

            // Also send as chat message
            _context.Messages.Add(new Message
            {
                SenderId = artisanId.Value,
                ReceiverId = customerId,
                Content =  "✅ I've accepted your request! I will set a price shortly after we conclude about the work.",
                CreatedAt = DateTime.Now,
                IsRead = false
            });
            _context.SaveChanges();

            return RedirectToAction("Chat", new { id = customerId });
        }

        [HttpPost]
        public IActionResult PassJob(int customerId, int messageId)
        {
            var artisanId = HttpContext.Session.GetInt32("UserId");
            if (artisanId == null) return RedirectToAction("Login", "Auth");

            var job = _context.Jobs
                .FirstOrDefault(j => j.ArtisanId == artisanId &&
                                     j.CustomerId == customerId &&
                                     j.Status == Servixa.Models.Enums.JobStatus.Pending);

            if (job != null)
            {
                job.Status = Servixa.Models.Enums.JobStatus.Cancelled;
                _context.SaveChanges();
            }

            var artisan = _context.Users.Find(artisanId);

            // Notify customer via notification system
            _engine.AddNotification(customerId, "❌",
                $"{artisan?.Name ?? "Your artisan"} declined your booking request.",
              $"/Message/Chat/{artisanId}", "job");

            // Also send as chat message
            _context.Messages.Add(new Message
            {
                SenderId = artisanId.Value,
                ReceiverId = customerId,
                Content = "❌ Sorry, I'm not available for this request right now.",
                CreatedAt = DateTime.Now,
                IsRead = false
            });
            _context.SaveChanges();

            return RedirectToAction("Chat", new { id = customerId });
        }
        [HttpPost]
        public IActionResult React(int messageId, string emoji)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return Unauthorized();

            var message = _context.Messages.Find(messageId);
            if (message == null) return NotFound();

            if (message.SenderId != userId && message.ReceiverId != userId)
                return Forbid();

            // Toggle — same emoji removes it, different emoji replaces it
            message.Reaction = message.Reaction == emoji ? "" : emoji;
            _context.SaveChanges();

            return Json(new { reaction = message.Reaction });
        }
    }
}