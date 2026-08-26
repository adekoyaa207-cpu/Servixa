using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Servixa.Models.Data;
using Servixa.Services;

namespace Servixa.Controllers
{
    public class MessageController : BaseController
    {
        private readonly AppDbContext _context;
        private readonly ServixaEngine _engine;
        private readonly Microsoft.AspNetCore.SignalR.IHubContext<Servixa.Hubs.ChatHub> _hub;

        public MessageController(AppDbContext context, ServixaEngine engine, Microsoft.AspNetCore.SignalR.IHubContext<Servixa.Hubs.ChatHub> hub) : base(context)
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
                .AsNoTracking()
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
                        LastMessage = GetMessagePreview(last, (int)userId),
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

            var otherUser = _context.Users.AsNoTracking().FirstOrDefault(u => u.Id == id);
            if (otherUser == null) return NotFound();

            var messages = _context.Messages
                .AsNoTracking()
                .Include(m => m.ReplyTo)
                .Include(m => m.SharedPost).ThenInclude(p => p!.User)
                .Where(m =>
                    (m.SenderId == myId && m.ReceiverId == id) ||
                    (m.SenderId == id && m.ReceiverId == myId))
                .OrderBy(m => m.CreatedAt)
                .ThenBy(m => m.Id)
                .ToList();

            var jobIds = messages.Where(m => m.JobId.HasValue).Select(m => m.JobId!.Value).Distinct().ToList();
            var jobsById = _context.Jobs.AsNoTracking().Where(j => jobIds.Contains(j.Id)).ToDictionary(j => j.Id);
            ViewBag.JobsById = jobsById;

            // NOTE: kept tracked (no AsNoTracking) — these rows get modified and saved below
            var unread = _context.Messages
                .Where(m => m.SenderId == id && m.ReceiverId == myId && !m.IsRead)
                .ToList();
            unread.ForEach(m => m.IsRead = true);
            _context.SaveChanges();

            var existingJob = _context.Jobs
                .AsNoTracking()
                .Where(j =>
                    (j.ArtisanId == myId && j.CustomerId == id) ||
                    (j.ArtisanId == id && j.CustomerId == myId))
                .OrderByDescending(j => j.CreatedAt)
                .FirstOrDefault();

            ViewBag.ExistingJob = existingJob;

            var pinnedMessage = messages
                .Where(m => m.IsPinned && !m.IsDeleted)
                .OrderByDescending(m => m.CreatedAt)
                .FirstOrDefault();

            ViewBag.PinnedMessage = pinnedMessage;
            var conversations = _context.Messages
                .AsNoTracking()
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
                        LastMessage = GetMessagePreview(last, (int)myId),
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

        private string GetMessagePreview(Message m, int viewerId)
        {
            if (m.IsDeleted) return "This message was deleted";
            if (m.IsFlagged) return "Message flagged";

            bool isMine = m.SenderId == viewerId;
            string prefix = isMine ? "You " : "";

            if (m.SharedPostId.HasValue)
                return prefix + "shared a post";

            var lower = m.ImageUrl?.ToLower() ?? "";
            bool isVoice = !string.IsNullOrEmpty(m.ImageUrl) && lower.Contains("voice");
            bool isVideo = !string.IsNullOrEmpty(m.ImageUrl) && (lower.Contains(".webm") || lower.Contains(".mp4") || lower.Contains("video")) && !isVoice;
            bool isImage = !string.IsNullOrEmpty(m.ImageUrl) && !isVoice && !isVideo;

            if (isVoice) return prefix + "sent a voice note";
            if (isVideo) return prefix + "sent a video";
            if (isImage) return prefix + "sent a photo";

            return m.Content;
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

                    if (replyTo.IsDeleted) replyPreview = "Deleted message";
                    else if (rVoice) replyPreview = "Voice message";
                    else if (rVideo) replyPreview = "Video";
                    else if (rImage) replyPreview = "Photo";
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
     DateTime.UtcNow < receiver.DmRestrictedUntil.Value)
                {
                    var remaining = receiver.DmRestrictedUntil.Value - DateTime.UtcNow;
                    string timeLeft = remaining.TotalHours >= 1
                        ? $"{(int)remaining.TotalHours} hour(s)"
                        : $"{(int)remaining.TotalMinutes} minute(s)";
                    var roleLabel = receiver.Role == "Customer" ? "customer" : "artisan";
                    return Json(new { error = $"This {roleLabel} is temporarily restricted from receiving messages for {timeLeft} due to a community guideline violation. Please try again later." });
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
                        CreatedAt = DateTime.UtcNow,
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
                Content = "✅ I've accepted your request! I will set a price shortly after we conclude about the work.",
                CreatedAt = DateTime.UtcNow,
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
                CreatedAt = DateTime.UtcNow,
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

            var otherUserId = message.SenderId == userId ? message.ReceiverId : message.SenderId;

            message.IsDeleted = true;
            message.Content = "";
            message.ImageUrl = null;
            _context.SaveChanges();

            var latest = _context.Messages
                .Where(m => (m.SenderId == userId && m.ReceiverId == otherUserId) ||
                            (m.SenderId == otherUserId && m.ReceiverId == userId))
                .OrderByDescending(m => m.CreatedAt)
                .FirstOrDefault();

            string preview = "";
            if (latest != null)
            {
                if (latest.IsDeleted)
                {
                    preview = "🚫 This message was deleted";
                }
                else
                {
                    var lower = latest.ImageUrl?.ToLower() ?? "";
                    bool isVoice = !string.IsNullOrEmpty(latest.ImageUrl) && lower.Contains("voice");
                    bool isVideo = !string.IsNullOrEmpty(latest.ImageUrl) && (lower.Contains(".webm") || lower.Contains(".mp4") || lower.Contains("video")) && !isVoice;
                    bool isImage = !string.IsNullOrEmpty(latest.ImageUrl) && !isVoice && !isVideo;

                    if (latest.SharedPostId.HasValue) preview = "Shared a post";
                    else if (isVoice) preview = "Voice message";
                    else if (isVideo) preview = "Video";
                    else if (isImage) preview = "Photo";
                    else preview = latest.Content;
                }
            }

            await _hub.Clients.Group("user-" + message.ReceiverId).SendAsync("MessageDeleted", new { messageId, preview });

            return Json(new { success = true, preview });
        }

        [HttpPost]
        public async Task<IActionResult> Pin(int messageId)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return Json(new { success = false, error = "Not logged in" });

            var message = _context.Messages.Include(m => m.Sender).FirstOrDefault(m => m.Id == messageId);
            if (message == null) return Json(new { success = false, error = "Message not found" });
            if (message.SenderId != userId && message.ReceiverId != userId) return Json(new { success = false, error = "Not allowed" });

            message.IsPinned = !message.IsPinned;
            _context.SaveChanges();

            var otherUserId = message.SenderId == userId ? message.ReceiverId : message.SenderId;

            var lower = message.ImageUrl?.ToLower() ?? "";
            bool isVoice = !string.IsNullOrEmpty(message.ImageUrl) && lower.Contains("voice");
            bool isVideo = !string.IsNullOrEmpty(message.ImageUrl) && (lower.Contains(".webm") || lower.Contains(".mp4") || lower.Contains("video")) && !isVoice;
            bool isImage = !string.IsNullOrEmpty(message.ImageUrl) && !isVoice && !isVideo;

            string preview;
            if (isVoice) preview = "Voice message";
            else if (isVideo) preview = "Video";
            else if (isImage) preview = "Photo";
            else preview = message.Content;

            var senderName = message.Sender?.Name ?? "";

            await _hub.Clients.Group("user-" + otherUserId).SendAsync("MessagePinned", new
            {
                messageId = message.Id,
                isPinned = message.IsPinned,
                preview,
                senderName
            });

            return Json(new { success = true, isPinned = message.IsPinned, preview, senderName });
        }

        [HttpPost]
        public async Task<IActionResult> Forward(int messageId, int toUserId)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return Json(new { success = false, error = "Not logged in" });

            var original = _context.Messages.Find(messageId);
            if (original == null) return Json(new { success = false, error = "Message not found" });

            // ── ADD THESE RESTRICTION CHECKS ──
            var receiver = _context.Users.Find(toUserId);
            if (receiver == null) return Json(new { success = false, error = "User not found" });

            if (receiver.IsBanned || receiver.IsSuspended)
            {
                return Json(new { error = "This account has been suspended for violating Servixa's community guidelines. You cannot forward messages to them." });
            }

            if (receiver.IsDmRestricted && receiver.DmRestrictedUntil.HasValue &&
                DateTime.UtcNow < receiver.DmRestrictedUntil.Value)
            {
                var remaining = receiver.DmRestrictedUntil.Value - DateTime.UtcNow;
                string timeLeft = remaining.TotalHours >= 1
                    ? $"{(int)remaining.TotalHours} hour(s)"
                    : $"{(int)remaining.TotalMinutes} minute(s)";
                var roleLabel = receiver.Role == "Customer" ? "customer" : "artisan";
                return Json(new { error = $"This {roleLabel} is temporarily restricted from receiving messages for {timeLeft} due to a community guideline violation. Please try again later." });
            }

            var forwarded = new Message
            {
                SenderId = userId.Value,
                ReceiverId = toUserId,
                Content = original.Content,
                ImageUrl = original.ImageUrl,
                SharedPostId = original.SharedPostId,
                IsForwarded = true,   // ← Mark as forwarded (see Fix 4 for model change)
                CreatedAt = DateTime.UtcNow,
                IsRead = false
            };

            _context.Messages.Add(forwarded);
            _context.SaveChanges();

            var lower = forwarded.ImageUrl?.ToLower() ?? "";
            bool isVoice = !string.IsNullOrEmpty(forwarded.ImageUrl) && lower.Contains("voice");
            bool isVideo = !string.IsNullOrEmpty(forwarded.ImageUrl) && (lower.Contains(".webm") || lower.Contains(".mp4") || lower.Contains("video")) && !isVoice;
            bool isImage = !string.IsNullOrEmpty(forwarded.ImageUrl) && !isVoice && !isVideo;

            string preview;
            if (forwarded.SharedPostId.HasValue) preview = "Shared a post";
            else if (isVoice) preview = "Voice message";
            else if (isVideo) preview = "Video";
            else if (isImage) preview = "Photo";
            else preview = forwarded.Content;

            // ── ADD: Broadcast via SignalR so recipient sees it live ──
            await _hub.Clients.Group("user-" + toUserId).SendAsync("ReceiveMessage", new
            {
                id = forwarded.Id,
                senderId = forwarded.SenderId,
                receiverId = forwarded.ReceiverId,
                content = forwarded.Content,
                imageUrl = forwarded.ImageUrl,
                isVoice,
                isVideo,
                isImage,
                isForwarded = true,
                replyPreview = (string?)null,
                createdAt = forwarded.CreatedAt
            });

            return Json(new { success = true, messageId = forwarded.Id, preview });
        }

        [HttpGet]
        public IActionResult GetConversations()
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return Unauthorized();

            var convs = _context.Messages
                .AsNoTracking()
                .Where(m => m.SenderId == userId || m.ReceiverId == userId)
                .GroupBy(m => m.SenderId == userId ? m.ReceiverId : m.SenderId)
                .Select(g => new {
                    otherUserId = g.Key,
                    otherUserName = _context.Users
                        .Where(u => u.Id == g.Key)
                        .Select(u => u.Name)
                        .FirstOrDefault(),
                    otherUserAvatar = _context.Users
                        .Where(u => u.Id == g.Key)
                        .Select(u => u.ProfileImageUrl)
                        .FirstOrDefault()
                })
                .ToList();

            return Json(convs);
        }

        [HttpPost]
        public async Task<IActionResult> SharePost(int postId, int receiverId)
        {
            var senderId = HttpContext.Session.GetInt32("UserId");
            if (senderId == null) return Json(new { error = "Not logged in" });

            var receiver = _context.Users.Find(receiverId);
            if (receiver == null) return Json(new { error = "User not found" });

            if (receiver.IsBanned || receiver.IsSuspended)
            {
                return Json(new { error = "This account has been suspended for violating Servixa's community guidelines. You cannot message them at this time." });
            }

            if (receiver.IsDmRestricted && receiver.DmRestrictedUntil.HasValue && DateTime.Now < receiver.DmRestrictedUntil.Value)
            {
                var remaining = receiver.DmRestrictedUntil.Value - DateTime.Now;
                string timeLeft = remaining.TotalHours >= 1
                    ? $"{(int)remaining.TotalHours} hour(s)"
                    : $"{(int)remaining.TotalMinutes} minute(s)";
                var roleLabel = receiver.Role == "Customer" ? "customer" : "artisan";
                return Json(new { error = $"This {roleLabel} is temporarily restricted from receiving messages for {timeLeft} due to a community guideline violation. Please try again later." });
            }

            var post = _context.Posts.Include(p => p.User).FirstOrDefault(p => p.Id == postId);
            if (post == null) return Json(new { error = "Post not found" });

            var senderName = _context.Users.Find(senderId.Value)?.Name ?? "Someone";

            var message = new Message
            {
                SenderId = senderId.Value,
                ReceiverId = receiverId,
                Content = "",
                SharedPostId = postId,
                CreatedAt = DateTime.UtcNow,
                IsRead = false
            };
            _context.Messages.Add(message);
            _context.SaveChanges();

            _engine.AddNotification(receiverId, "📤",
                $"{senderName} shared a post with you",
                $"/Message/Chat/{senderId}", "message");

            await _hub.Clients.Group("user-" + receiverId).SendAsync("ReceiveMessage", new
            {
                id = message.Id,
                senderId = message.SenderId,
                receiverId = message.ReceiverId,
                content = "",
                imageUrl = (string?)null,
                isVoice = false,
                isVideo = false,
                isImage = false,
                replyPreview = (string?)null,
                createdAt = message.CreatedAt,
                sharedPost = new
                {
                    id = post.Id,
                    caption = post.Caption,
                    imageUrl = post.ImageUrl,
                    videoUrl = post.VideoUrl,
                    userName = post.User?.Name,
                    userAvatar = post.User?.ProfileImageUrl
                }
            });

            return Json(new { success = true, messageId = message.Id });
        }
    }

}