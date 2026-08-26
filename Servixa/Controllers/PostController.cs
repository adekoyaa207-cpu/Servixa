using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Servixa.Models.Data;
using Servixa.Services;
using CloudinaryDotNet;
using CloudinaryDotNet.Actions;

namespace Servixa.Controllers
{
    public class PostController : BaseController
    {
        private readonly AppDbContext _context;
        private readonly ServixaEngine _engine;
        private readonly Cloudinary _cloudinary;

        public PostController(AppDbContext context, ServixaEngine engine, Cloudinary cloudinary) : base(context)
        {
            _context = context;
            _engine = engine;
            _cloudinary = cloudinary;
        }

        public IActionResult Create()
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            var role = HttpContext.Session.GetString("UserRole");
            if (userId == null) return RedirectToAction("Login", "Auth");
            if (role != "Artisan") return RedirectToAction("Index", "Home");
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> Create(string caption, string? content, IFormFile? image,
             IFormFile? video, string? location, bool commentsDisabled = false,
             bool hideLikeCount = false, string? cssFilter = "none",
             string? taggedUsers = null, double trimStart = 0, double trimEnd = 0)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return RedirectToAction("Login", "Auth");

            string imageUrl = "";
            string videoUrl = "";

            // ── Upload image to Cloudinary ──
            if (image != null && image.Length > 0)
            {
                using var stream = image.OpenReadStream();
                var uploadParams = new ImageUploadParams
                {
                    File = new FileDescription(image.FileName, stream),
                    Folder = "servixa/posts",
                    Transformation = GetCloudinaryTransformation(cssFilter)
                };
                var result = await _cloudinary.UploadAsync(uploadParams);
                if (result.Error != null)
                {
                    TempData["Error"] = "Image upload failed. Please try again.";
                    return View();
                }
                imageUrl = result.SecureUrl.ToString();
            }

            // ── Upload video to Cloudinary ──
            if (video != null && video.Length > 0)
            {
                using var stream = video.OpenReadStream();

                var transformation = new Transformation().Quality("auto").FetchFormat("mp4");

                if (trimEnd > trimStart && trimEnd > 0)
                {
                    transformation = transformation
                        .StartOffset(trimStart.ToString("F2"))
                        .EndOffset(trimEnd.ToString("F2"));
                }

                var uploadParams = new VideoUploadParams
                {
                    File = new FileDescription(video.FileName, stream),
                    Folder = "servixa/videos",
                    Transformation = transformation
                };

                var result = await _cloudinary.UploadAsync(uploadParams);
                if (result.Error != null)
                {
                    TempData["Error"] = "Video upload failed. Please try again.";
                    return View();
                }

                videoUrl = result.SecureUrl.ToString();
            }

            var post = new Post
            {
                UserId = userId.Value,
                Caption = caption ?? "",
                Content = content ?? "",
                ImageUrl = imageUrl,
                VideoUrl = videoUrl,
                CreatedAt = DateTime.UtcNow,
                Location = location ?? "",
                CommentsDisabled = commentsDisabled,
                HideLikeCount = hideLikeCount
            };
            _context.Posts.Add(post);
            _context.SaveChanges();

            // ── Process explicitly tagged users (from Tag People button) ──
            if (!string.IsNullOrWhiteSpace(taggedUsers))
            {
                var poster = _context.Users.Find(userId.Value);
                var tagIds = taggedUsers.Split(',', StringSplitOptions.RemoveEmptyEntries)
                    .Select(x => int.TryParse(x.Trim(), out var id) ? id : 0)
                    .Where(id => id > 0 && id != userId.Value)
                    .Distinct()
                    .ToList();

                foreach (var tagId in tagIds)
                {
                    if (!_context.PostTags.Any(pt => pt.PostId == post.Id && pt.UserId == tagId))
                    {
                        _context.PostTags.Add(new PostTag { PostId = post.Id, UserId = tagId });
                        _engine.AddNotification(tagId, "🏷️",
                            $"{poster?.Name ?? "Someone"} tagged you in a post.",
                            $"/Post/Detail/{post.Id}", "tag");
                    }
                }
                _context.SaveChanges();
            }

           

            return RedirectToAction("Index", "Profile");
        }

        private Transformation? GetCloudinaryTransformation(string? filterName)
        {
            switch (filterName)
            {
                case "Original":
                case "none":
                case null:
                    return null;
                case "Clarendon":
                    return new Transformation().Effect("contrast:20").Chain().Effect("saturation:35");
                case "Gingham":
                    return new Transformation().Effect("brightness:5").Chain().Effect("hue:-10").Chain().Effect("saturation:-20");
                case "Moon":
                    return new Transformation().Effect("grayscale").Chain().Effect("contrast:10").Chain().Effect("brightness:10");
                case "Lark":
                    return new Transformation().Effect("contrast:-10").Chain().Effect("brightness:10").Chain().Effect("saturation:20");
                case "Reyes":
                    return new Transformation().Effect("sepia:22").Chain().Effect("contrast:-15").Chain().Effect("brightness:10").Chain().Effect("saturation:-25");
                case "Juno":
                    return new Transformation().Effect("saturation:40").Chain().Effect("contrast:5").Chain().Effect("hue:-5");
                case "Slumber":
                    return new Transformation().Effect("saturation:-34").Chain().Effect("brightness:5").Chain().Effect("sepia:12");
                case "Crema":
                    return new Transformation().Effect("contrast:-10").Chain().Effect("saturation:-20").Chain().Effect("sepia:15").Chain().Effect("brightness:5");
                case "Ludwig":
                    return new Transformation().Effect("contrast:5").Chain().Effect("brightness:5").Chain().Effect("saturation:-10");
                case "Aden":
                    return new Transformation().Effect("hue:-20").Chain().Effect("contrast:-10").Chain().Effect("saturation:-15").Chain().Effect("brightness:20");
                case "Mayfair":
                    return new Transformation().Effect("contrast:10").Chain().Effect("saturation:10").Chain().Effect("brightness:15");
                case "Rise":
                    return new Transformation().Effect("brightness:5").Chain().Effect("sepia:20").Chain().Effect("contrast:-10").Chain().Effect("saturation:-10");
                case "Hudson":
                    return new Transformation().Effect("brightness:20").Chain().Effect("contrast:-10").Chain().Effect("saturation:10");
                case "Valencia":
                    return new Transformation().Effect("contrast:8").Chain().Effect("brightness:8").Chain().Effect("saturation:20").Chain().Effect("sepia:12");
                case "Lo-Fi":
                    return new Transformation().Effect("saturation:50").Chain().Effect("contrast:20");
                case "Sierra":
                    return new Transformation().Effect("contrast:-20").Chain().Effect("saturation:-35").Chain().Effect("brightness:10");
                case "Willow":
                    return new Transformation().Effect("saturation:-50").Chain().Effect("contrast:-5").Chain().Effect("brightness:10");
                case "X-Pro II":
                    return new Transformation().Effect("contrast:10").Chain().Effect("saturation:40");
                case "Noir":
                    return new Transformation().Effect("grayscale").Chain().Effect("contrast:30").Chain().Effect("brightness:-10");
                default:
                    return null;
            }
        }

        // ── Username search for @mention autocomplete ──
        [HttpGet]
        public IActionResult SearchUsers(string q)
        {
            if (string.IsNullOrWhiteSpace(q) || q.Length < 1)
                return Json(new List<object>());

            var users = _context.Users
                .Where(u => u.Name.Contains(q) || u.Username.Contains(q))
                .Take(6)
                .Select(u => new
                {
                    id = u.Id,
                    name = u.Name,
                    handle = u.Username,
                    avatar = u.ProfileImageUrl
                })
                .ToList();

            return Json(users);
        }

        [HttpPost]
        public IActionResult Like(int postId)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return Unauthorized();

            var existing = _context.Likes.FirstOrDefault(l => l.PostId == postId && l.UserId == userId);

            bool liked;
            if (existing != null) { _context.Likes.Remove(existing); liked = false; }
            else { _context.Likes.Add(new Like { PostId = postId, UserId = (int)userId }); liked = true; }

            _context.SaveChanges();
            var count = _context.Likes.Count(l => l.PostId == postId);
            var post = _context.Posts.FirstOrDefault(p => p.Id == postId);
            if (post != null && liked) _engine.NotifyLike(userId.Value, post.UserId, postId);

            return Json(new { liked, count });
        }

        [HttpPost]
        public IActionResult Save(int postId)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return Unauthorized();

            var existing = _context.Saves.FirstOrDefault(s => s.PostId == postId && s.UserId == userId);

            bool saved;
            if (existing != null) { _context.Saves.Remove(existing); saved = false; }
            else { _context.Saves.Add(new Save { PostId = postId, UserId = (int)userId }); saved = true; }

            _context.SaveChanges();
            var post = _context.Posts.FirstOrDefault(p => p.Id == postId);
            if (post != null && saved) _engine.NotifySave(userId.Value, post.UserId, postId);

            return Json(new { saved });
        }

        [HttpPost]
        public IActionResult EditComment(int commentId, string content)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            var comment = _context.Comments.FirstOrDefault(c => c.Id == commentId);

            if (comment == null || comment.UserId != userId) return Forbid();
            if ((DateTime.UtcNow - comment.CreatedAt).TotalMinutes > 15)
                return Json(new { success = false, message = "Edit window has expired." });
            if (string.IsNullOrWhiteSpace(content)) return BadRequest();

            comment.Content = content;
            comment.IsEdited = true;
            _context.SaveChanges();

            return Json(new { success = true, content = comment.Content });
        }

        public IActionResult Detail(int id, string? source = null, int? profileUserId = null)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return RedirectToAction("Login", "Auth");

            var post = _context.Posts
                .Include(p => p.User)
                .Include(p => p.Likes)
                .Include(p => p.PostTags).ThenInclude(t => t.User)
                .Include(p => p.Comments.Where(c => c.ParentCommentId == null))
                    .ThenInclude(c => c.User)
                .Include(p => p.Comments.Where(c => c.ParentCommentId == null))
                    .ThenInclude(c => c.Likes)
                .Include(p => p.Comments.Where(c => c.ParentCommentId == null))
                    .ThenInclude(c => c.Replies).ThenInclude(r => r.User)
                .Include(p => p.Comments.Where(c => c.ParentCommentId == null))
                    .ThenInclude(c => c.Replies).ThenInclude(r => r.Likes)
                .FirstOrDefault(p => p.Id == id);

            if (post == null) return NotFound();

            ViewBag.CurrentUserId = userId;
            ViewBag.CurrentUserRole = HttpContext.Session.GetString("UserRole");
            ViewBag.IsSaved = _context.Saves.Any(s => s.UserId == userId.Value && s.PostId == post.Id);

            // Build navigation IDs based on source
            List<int> orderedIds;

            switch (source)
            {
                case "liked":
                    var likedByUser = profileUserId ?? userId.Value;
                    orderedIds = _context.Likes
                        .Where(l => l.UserId == likedByUser)
                        .Include(l => l.Post)
                        .Where(l => l.Post != null)
                        .OrderByDescending(l => l.Post!.CreatedAt)
                        .Select(l => l.PostId)
                        .ToList();
                    break;

                case "saved":
                    var savedByUser = profileUserId ?? userId.Value;
                    orderedIds = _context.Saves
                        .Where(s => s.UserId == savedByUser)
                        .Include(s => s.Post)
                        .Where(s => s.Post != null)
                        .OrderByDescending(s => s.Post!.CreatedAt)
                        .Select(s => s.PostId)
                        .ToList();
                    break;

                case "tagged":
                    var taggedUser = profileUserId ?? userId.Value;
                    orderedIds = _context.PostTags
                        .Where(t => t.UserId == taggedUser)
                        .Include(t => t.Post)
                        .Where(t => t.Post != null)
                        .OrderByDescending(t => t.Post!.CreatedAt)
                        .Select(t => t.PostId)
                        .ToList();
                    break;

                case "clips":
                    var clipsUser = profileUserId ?? post.UserId;
                    orderedIds = _context.Posts
                        .Where(p => p.UserId == clipsUser && p.VideoUrl != null && p.VideoUrl != "")
                        .OrderByDescending(p => p.CreatedAt)
                        .Select(p => p.Id)
                        .ToList();
                    break;

                case "profile":
                    var profileUser = profileUserId ?? post.UserId;
                    orderedIds = _context.Posts
                        .Where(p => p.UserId == profileUser)
                        .OrderByDescending(p => p.CreatedAt)
                        .Select(p => p.Id)
                        .ToList();
                    break;

                default:
                    // Home feed — all posts
                    orderedIds = _context.Posts
                        .OrderByDescending(p => p.CreatedAt)
                        .Select(p => p.Id)
                        .ToList();
                    break;
            }

            var postIndex = orderedIds.IndexOf(id);
            ViewBag.NextPostId = (postIndex >= 0 && postIndex < orderedIds.Count - 1)
                ? orderedIds[postIndex + 1] : 0;
            ViewBag.PrevPostId = (postIndex > 0)
                ? orderedIds[postIndex - 1] : 0;

            return View(post);
        }

        [HttpPost]
        public IActionResult Comment(int postId, string content, int? parentCommentId = null)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return Unauthorized();

            var checkPost = _context.Posts.FirstOrDefault(p => p.Id == postId);
            if (checkPost != null && checkPost.CommentsDisabled)
                return BadRequest(new { message = "Comments are turned off for this post." });

            if (string.IsNullOrWhiteSpace(content)) return BadRequest();

            var comment = new Comment
            {
                PostId = postId,
                UserId = userId.Value,
                Content = content,
                CreatedAt = DateTime.UtcNow,
                IsEdited = false,
                ParentCommentId = parentCommentId
            };
            _context.Comments.Add(comment);
            _context.SaveChanges();

            var saved = _context.Comments
                .Include(c => c.User)
                .First(c => c.Id == comment.Id);

            var post = _context.Posts.FirstOrDefault(p => p.Id == postId);
            if (post != null && parentCommentId == null)
                _engine.NotifyComment(userId.Value, post.UserId, postId);

            if (parentCommentId != null)
            {
                var parent = _context.Comments.FirstOrDefault(c => c.Id == parentCommentId);
                if (parent != null && parent.UserId != userId.Value)
                {
                    var replier = _context.Users.Find(userId.Value);
                    _engine.AddNotification(parent.UserId, "💬",
                        $"{replier?.Name ?? "Someone"} replied to your comment.",
                        $"/Post/Detail/{postId}", "comment");
                }
            }

            return Json(new
            {
                id = saved.Id,
                content = saved.Content,
                userName = saved.User!.Username,
                userHandle = saved.User.Username,
                userAvatar = saved.User.ProfileImageUrl,
                userId = saved.UserId,
                isVerified = saved.User.IsVerified,
                createdAt = saved.CreatedAt.ToString("o"),
                parentCommentId = saved.ParentCommentId,
                isOwn = true,
                totalCommentCount = _context.Comments.Count(c => c.PostId == postId)
            });
        }

        [HttpGet]
        public IActionResult GetComments(int postId)
        {
            var currentUserId = HttpContext.Session.GetInt32("UserId") ?? 0;

            var raw = _context.Comments
                .Include(c => c.User)
                .Include(c => c.Likes)
                .Include(c => c.Replies).ThenInclude(r => r.User)
                .Include(c => c.Replies).ThenInclude(r => r.Likes)
                .Where(c => c.PostId == postId && c.ParentCommentId == null)
                .OrderByDescending(c => c.CreatedAt)
                .ToList();

            var comments = raw.Select(c => new
            {
                id = c.Id,
                content = c.Content,
                userName = c.User!.Username,
                userHandle = c.User.Username,
                userAvatar = c.User.ProfileImageUrl,
                userId = c.UserId,
                isVerified = c.User.IsVerified,
                createdAt = c.CreatedAt.ToString("o"),
                likeCount = c.Likes.Count,
                liked = c.Likes.Any(l => l.UserId == currentUserId),
                canEdit = c.UserId == currentUserId && (DateTime.UtcNow - c.CreatedAt).TotalMinutes <= 15,
                isEdited = c.IsEdited,
                replies = c.Replies
         .OrderByDescending(r => r.CreatedAt)
         .Select(r => new
         {
             id = r.Id,
             content = r.Content,
             userName = r.User!.Username,
             userHandle = r.User.Username,
             userAvatar = r.User.ProfileImageUrl,
             userId = r.UserId,
             isVerified = r.User.IsVerified,
             createdAt = r.CreatedAt.ToString("o"),
             likeCount = r.Likes.Count,
             liked = r.Likes.Any(l => l.UserId == currentUserId),
             parentCommentId = r.ParentCommentId,
             canEdit = r.UserId == currentUserId && (DateTime.UtcNow - r.CreatedAt).TotalMinutes <= 15,
             isEdited = r.IsEdited
         })
         .ToList()
            })
 .ToList();

            return Json(comments);
        }

        [HttpPost]
        public IActionResult LikeComment(int commentId)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return Unauthorized();

            var existing = _context.CommentLikes
                .FirstOrDefault(l => l.CommentId == commentId && l.UserId == userId);

            bool liked;
            if (existing != null) { _context.CommentLikes.Remove(existing); liked = false; }
            else
            {
                _context.CommentLikes.Add(new CommentLike { CommentId = commentId, UserId = userId.Value });
                liked = true;
            }

            _context.SaveChanges();
            var count = _context.CommentLikes.Count(l => l.CommentId == commentId);

            if (liked)
            {
                var comment = _context.Comments.FirstOrDefault(c => c.Id == commentId);
                if (comment != null && comment.UserId != userId.Value)
                {
                    var liker = _context.Users.Find(userId.Value);
                    _engine.AddNotification(comment.UserId, "❤️",
                        $"{liker?.Name ?? "Someone"} liked your comment.",
                        $"/Post/Detail/{comment.PostId}", "like");
                }
            }

            return Json(new { liked, count });
        }

        [HttpPost]
        public async Task<IActionResult> DeletePost(int postId)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return Unauthorized();

            var post = _context.Posts.FirstOrDefault(p => p.Id == postId);
            if (post == null || post.UserId != userId) return Forbid();

            // Delete comment likes first
            var commentIds = _context.Comments
                .Where(c => c.PostId == postId)
                .Select(c => c.Id)
                .ToList();

            var commentLikes = _context.CommentLikes
                .Where(cl => commentIds.Contains(cl.CommentId))
                .ToList();
            _context.CommentLikes.RemoveRange(commentLikes);

            var comments = _context.Comments
                .Where(c => c.PostId == postId)
                .ToList();
            _context.Comments.RemoveRange(comments);

            var likes = _context.Likes
                .Where(l => l.PostId == postId)
                .ToList();
            _context.Likes.RemoveRange(likes);

            var saves = _context.Saves
                .Where(s => s.PostId == postId)
                .ToList();
            _context.Saves.RemoveRange(saves);

            var tags = _context.PostTags
                .Where(t => t.PostId == postId)
                .ToList();
            _context.PostTags.RemoveRange(tags);

            _context.Posts.Remove(post);
            _context.SaveChanges();

            // ── Delete from Cloudinary ──
            if (!string.IsNullOrEmpty(post.ImageUrl))
            {
                var publicId = ExtractCloudinaryPublicId(post.ImageUrl);
                if (publicId != null)
                    await _cloudinary.DestroyAsync(new DeletionParams(publicId));
            }

            if (!string.IsNullOrEmpty(post.VideoUrl))
            {
                var publicId = ExtractCloudinaryPublicId(post.VideoUrl);
                if (publicId != null)
                    await _cloudinary.DestroyAsync(new DeletionParams(publicId) { ResourceType = ResourceType.Video });
            }

            return Json(new { success = true });
        }

        private string? ExtractCloudinaryPublicId(string url)
        {
            try
            {
                // e.g. https://res.cloudinary.com/demo/image/upload/v123456/servixa/posts/abc123.jpg
                // returns: servixa/posts/abc123
                var uri = new Uri(url);
                var segments = uri.AbsolutePath.Split('/');
                var uploadIndex = Array.IndexOf(segments, "upload");
                if (uploadIndex < 0) return null;

                // Skip "upload" and the version segment (v123456)
                var afterUpload = segments.Skip(uploadIndex + 1).ToArray();
                if (afterUpload[0].StartsWith("v") && long.TryParse(afterUpload[0][1..], out _))
                    afterUpload = afterUpload.Skip(1).ToArray();

                var publicIdWithExt = string.Join("/", afterUpload);
                // Remove file extension
                var dot = publicIdWithExt.LastIndexOf('.');
                return dot >= 0 ? publicIdWithExt[..dot] : publicIdWithExt;
            }
            catch { return null; }
        }

        [HttpPost]
        public IActionResult ToggleHideLikes(int postId)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return Unauthorized();

            var post = _context.Posts.FirstOrDefault(p => p.Id == postId);
            if (post == null || post.UserId != userId) return Forbid();

            post.HideLikeCount = !post.HideLikeCount;
            _context.SaveChanges();

            return Json(new { success = true, hidden = post.HideLikeCount });
        }

        [HttpPost]
        public IActionResult ToggleComments(int postId)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return Unauthorized();

            var post = _context.Posts.FirstOrDefault(p => p.Id == postId);
            if (post == null || post.UserId != userId) return Forbid();

            post.CommentsDisabled = !post.CommentsDisabled;
            _context.SaveChanges();

            return Json(new { success = true, disabled = post.CommentsDisabled });
        }

        [HttpPost]
        public IActionResult EditCaption(int postId, string caption)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return Unauthorized();

            var post = _context.Posts.FirstOrDefault(p => p.Id == postId);
            if (post == null || post.UserId != userId) return Forbid();

            post.Caption = caption ?? "";
            _context.SaveChanges();

            return Json(new { success = true, caption = post.Caption });
        }


        [HttpPost]
        public IActionResult AddArtisanFromFeed(int artisanId)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return Json(new { success = false, error = "Not logged in" });

            var role = HttpContext.Session.GetString("UserRole");
            if (role != "Customer") return Json(new { success = false, error = "Only customers can save artisans." });

            bool alreadyAdded = _context.ArtisanContacts.Any(c => c.CustomerId == userId && c.ArtisanId == artisanId);
            if (!alreadyAdded)
            {
                _context.ArtisanContacts.Add(new ArtisanContact
                {
                    CustomerId = userId.Value,
                    ArtisanId = artisanId
                });
                _context.SaveChanges();
            }

            return Json(new { success = true });
        }
    }
}