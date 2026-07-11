using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Servixa.Models.Data;
using Servixa.Services;

namespace Servixa.Controllers
{
    public class MessageController : Controller
    {
        private readonly AppDbContext _context;
        private readonly ServixaEngine _engine;
        private readonly Microsoft.AspNetCore.SignalR.IHubContext<Servixa.Hubs.ChatHub> _hub;

        public MessageController(AppDbContext context, ServixaEngine engine, Microsoft.AspNetCore.SignalR.IHubContext<Servixa.Hubs.ChatHub> hub)
        {
            _context = context;
            _engine = engine;
            _hub = hub;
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
        private async Task BroadcastNewMessage(Message msg, int toUserId)
        {
            string? replyPreview = null;
            if (msg.ReplyToId.HasValue)
            {
                var replyTo = _context.Messages.Find(msg.ReplyToId.Value);
                if (replyTo != null)
                {
                    var rLower = replyTo.ImageUrl?.ToLower() ?? "";
                    bool rVoice = !string.IsNullOrEmpty(replyTo.ImageUrl) && rLower.Contains("voice");
                    bool rVideo = !string.IsNullOrEmpty(replyTo.ImageUrl) && (rLower.Contains(".webm") || rLower.Contains(".mp4") || rLower.Contains("video")) && !rVoice;
                    bool rImage = !string.IsNullOrEmpty(replyTo.ImageUrl) && !rVoice && !rVideo;

                    if (replyTo.IsDeleted) replyPreview = "🚫 Deleted message";
                    else if (rVoice) replyPreview = "🎤 Voice message";
                    else if (rVideo) replyPreview = "🎥 Video";
                    else if (rImage) replyPreview = "📷 Photo";
                    else replyPreview = replyTo.Content.Length > 50 ? replyTo.Content.Substring(0, 50) + "..." : replyTo.Content;
                }
            }

            var imgLower = msg.ImageUrl?.ToLower() ?? "";
            bool isVoice = !string.IsNullOrEmpty(msg.ImageUrl) && imgLower.Contains("voice");
            bool isVideo = !string.IsNullOrEmpty(msg.ImageUrl) && (imgLower.Contains(".webm") || imgLower.Contains(".mp4") || imgLower.Contains("video")) && !isVoice;
            bool isImage = !string.IsNullOrEmpty(msg.ImageUrl) && !isVoice && !isVideo;

            await _hub.Clients.Group("user-" + toUserId).SendAsync("ReceiveMessage", new
            {
                id = msg.Id,
                senderId = msg.SenderId,
                receiverId = msg.ReceiverId,
                content = msg.Content,
                imageUrl = msg.ImageUrl,
                isVoice,
                isVideo,
                isImage,
                replyPreview,
                createdAt = msg.CreatedAt
            });
        }
        [HttpPost]
        public async Task<IActionResult> Send(int receiverId, string content,
      int? replyToId, List<IFormFile>? images)
        {
            var senderId = HttpContext.Session.GetInt32("UserId");
            if (senderId == null) return Json(new { error = "Not logged in" });

            var receiver = _context.Users.Find(receiverId);
            if (receiver != null)
            {
                if (receiver.IsBanned || receiver.IsSuspended)
                {
                    return Json(new { error = "This account has been suspended for violating Servixa's community guidelines. You cannot message them at this time." });
                }

                if (receiver.IsDmRestricted && receiver.DmRestrictedUntil.HasValue &&
                    DateTime.Now < receiver.DmRestrictedUntil.Value)
                {
                    var remaining = receiver.DmRestrictedUntil.Value - DateTime.Now;
                    string timeLeft = remaining.TotalHours >= 1
                        ? $"{(int)remaining.TotalHours} hour(s)"
                        : $"{(int)remaining.TotalMinutes} minute(s)";
                    return Json(new { error = $"This artisan is temporarily restricted from receiving messages for {timeLeft} due to a community guideline violation. Please try again later." });
                }
            }

            var sender = _context.Users.Find(senderId);
            Directory.CreateDirectory("wwwroot/images/messages");

            bool hasImages = images != null && images.Any(f => f != null && f.Length > 0);
            var messageIds = new List<int>();

            if (hasImages)
            {
                if (!string.IsNullOrWhiteSpace(content))
                {
                    try
                    {
                        var textMsg = _engine.SendMessage(senderId.Value, receiverId, content);
                        if (replyToId.HasValue)
                        {
                            textMsg.ReplyToId = replyToId;
                            _context.SaveChanges();
                        }
                        messageIds.Add(textMsg.Id);
                        await BroadcastNewMessage(textMsg, receiverId);
                    }
                    catch (Exception ex)
                    {
                        return Json(new { error = ex.Message, messageIds });
                    }
                }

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
                    _context.SaveChanges();
                    messageIds.Add(msg.Id);
                    await BroadcastNewMessage(msg, receiverId);
                }

                _engine.AddNotification(receiverId, "📷",
                    $"{sender?.Name ?? "Someone"} sent you a photo",
                    $"/Message/Chat/{senderId}", "message");
            }
            else if (!string.IsNullOrWhiteSpace(content))
            {
                try
                {
                    var textMsg = _engine.SendMessage(senderId.Value, receiverId, content);
                    if (replyToId.HasValue)
                    {
                        textMsg.ReplyToId = replyToId;
                        _context.SaveChanges();
                    }
                    messageIds.Add(textMsg.Id);
                    await BroadcastNewMessage(textMsg, receiverId);
                }
                catch (Exception ex)
                {
                    return Json(new { error = ex.Message });
                }
            }

            return Json(new { messageIds });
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
        [Produces("application/json")]
        public async Task<IActionResult> React(int messageId, string emoji)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return Unauthorized();

            var message = _context.Messages.Find(messageId);
            if (message == null) return NotFound();

            if (message.SenderId != userId && message.ReceiverId != userId)
                return Forbid();

            var newReaction = (message.Reaction ?? "") == emoji ? "" : emoji;

            message.Reaction = newReaction;
            _context.Entry(message).State = EntityState.Modified;
            _context.SaveChanges();

            var otherUserId = message.SenderId == userId ? message.ReceiverId : message.SenderId;
            await _hub.Clients.Group("user-" + otherUserId).SendAsync("MessageReacted", new { messageId, reaction = newReaction });

            return Json(new { reaction = newReaction });
        }

        [HttpPost]
        public async Task<IActionResult> Delete(int messageId)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return Json(new { success = false, error = "Not logged in" });

            var message = _context.Messages.Find(messageId);
            if (message == null) return Json(new { success = false, error = "Message not found" });
            if (message.SenderId != userId) return Json(new { success = false, error = "You can only delete your own messages" });

            message.IsDeleted = true;
            message.Content = "";
            message.ImageUrl = null;
            _context.SaveChanges();

            await _hub.Clients.Group("user-" + message.ReceiverId).SendAsync("MessageDeleted", new { messageId });

            return Json(new { success = true });
        }

        [HttpPost]
        public IActionResult Pin(int messageId)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return Json(new { success = false, error = "Not logged in" });

            var message = _context.Messages.Find(messageId);
            if (message == null) return Json(new { success = false, error = "Message not found" });
            if (message.SenderId != userId && message.ReceiverId != userId) return Json(new { success = false, error = "Not allowed" });

            message.IsPinned = !message.IsPinned;
            _context.SaveChanges();

            return Json(new { success = true, isPinned = message.IsPinned });
        }

        [HttpPost]
        public IActionResult Forward(int messageId, int toUserId)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return Json(new { success = false, error = "Not logged in" });

            var original = _context.Messages.Find(messageId);
            if (original == null) return Json(new { success = false, error = "Message not found" });

            var forwarded = new Message
            {
                SenderId = userId.Value,
                ReceiverId = toUserId,
                Content = original.Content,
                ImageUrl = original.ImageUrl,
                CreatedAt = DateTime.Now,
                IsRead = false
            };
            _context.Messages.Add(forwarded);
            _context.SaveChanges();

            return Json(new { success = true, messageId = forwarded.Id });
        }
    }
}