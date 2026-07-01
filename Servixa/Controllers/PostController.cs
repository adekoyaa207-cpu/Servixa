using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Servixa.Models.Data;
using Servixa.Services;
using CloudinaryDotNet;
using CloudinaryDotNet.Actions;

namespace Servixa.Controllers
{
    public class PostController : Controller
    {
        private readonly AppDbContext _context;
        private readonly ServixaEngine _engine;
        private readonly Cloudinary _cloudinary;

        public PostController(AppDbContext context, ServixaEngine engine, Cloudinary cloudinary)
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
            bool hideLikeCount = false, string? cssFilter = "none")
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
                var uploadParams = new VideoUploadParams
                {
                    File = new FileDescription(video.FileName, stream),
                    Folder = "servixa/videos",
                    EagerTransforms = new List<Transformation>
                    {
                        new Transformation().Quality("auto").FetchFormat("mp4")
                    }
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
                CreatedAt = DateTime.Now,
                Location = location ?? "",
                CommentsDisabled = commentsDisabled,
                HideLikeCount = hideLikeCount
            };
            _context.Posts.Add(post);
            _context.SaveChanges();

            // ── Parse @mentions from caption ──
            if (!string.IsNullOrWhiteSpace(caption))
            {
                var matches = System.Text.RegularExpressions.Regex.Matches(caption, "@(\\w+)");
                var taggedNames = matches
                    .Select(m => m.Groups[1].Value)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();

                if (taggedNames.Any())
                {
                    var taggedUsers = _context.Users
                        .Where(u => taggedNames.Any(n => u.Username.ToLower() == n.ToLower()))
                        .ToList();

                    var poster = _context.Users.Find(userId.Value);

                    foreach (var tagged in taggedUsers)
                    {
                        if (tagged.Id == userId.Value) continue;
                        _context.PostTags.Add(new PostTag { PostId = post.Id, UserId = tagged.Id });
                        _engine.AddNotification(tagged.Id, "🏷️",
                            $"{poster?.Name ?? "Someone"} tagged you in a post.",
                            $"/Post/Detail/{post.Id}", "tag");
                    }
                    _context.SaveChanges();
                }
            }

            return RedirectToAction("Index", "Profile");
        }

        private Transformation? GetCloudinaryTransformation(string? filter)
        {
            return filter switch
            {
                "grayscale(1)" => new Transformation().Effect("grayscale"),
                "contrast(0.85) brightness(1.1) saturate(0.8)" =>
                    new Transformation().Effect("contrast:-15").Effect("brightness:10").Effect("saturation:-20"),
                "sepia(0.35) saturate(1.3) brightness(1.05)" =>
                    new Transformation().Effect("sepia:35").Effect("saturation:30").Effect("brightness:5"),
                "saturate(1.6) contrast(1.1)" =>
                    new Transformation().Effect("saturation:60").Effect("contrast:10"),
                "grayscale(1) contrast(1.3) brightness(0.9)" =>
                    new Transformation().Effect("grayscale").Effect("contrast:30").Effect("brightness:-10"),
                "brightness(1.25) contrast(0.95)" =>
                    new Transformation().Effect("brightness:25").Effect("contrast:-5"),
                _ => null
            };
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
            if ((DateTime.Now - comment.CreatedAt).TotalMinutes > 15)
                return Json(new { success = false, message = "Edit window has expired." });
            if (string.IsNullOrWhiteSpace(content)) return BadRequest();

            comment.Content = content;
            comment.IsEdited = true;
            _context.SaveChanges();

            return Json(new { success = true, content = comment.Content });
        }

        public IActionResult Detail(int id)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return RedirectToAction("Login", "Auth");

            var post = _context.Posts
                .Include(p => p.User)
                .Include(p => p.Likes)
                .Include(p => p.Comments.Where(c => c.ParentCommentId == null))
                    .ThenInclude(c => c.User)
                .Include(p => p.Comments.Where(c => c.ParentCommentId == null))
                    .ThenInclude(c => c.Likes)
                .Include(p => p.Comments.Where(c => c.ParentCommentId == null))
                    .ThenInclude(c => c.Replies)
                        .ThenInclude(r => r.User)
                .Include(p => p.Comments.Where(c => c.ParentCommentId == null))
                    .ThenInclude(c => c.Replies)
                        .ThenInclude(r => r.Likes)
                .FirstOrDefault(p => p.Id == id);

            if (post == null) return NotFound();

            ViewBag.CurrentUserId = userId;

            var isSaved = _context.Saves
                .Any(s => s.UserId == userId.Value && s.PostId == post.Id);

            ViewBag.IsSaved = isSaved;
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
                CreatedAt = DateTime.Now,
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
                createdAt = saved.CreatedAt.ToString("o"),
                parentCommentId = saved.ParentCommentId,
                isOwn = true,
                totalCommentCount = _context.Comments.Count(c => c.PostId == postId)
            });
        }

        [HttpGet]
        public IActionResult GetComments(int postId)
        {
            var comments = _context.Comments
                .Include(c => c.User)
                .Include(c => c.Likes)
                .Include(c => c.Replies).ThenInclude(r => r.User)
                .Include(c => c.Replies).ThenInclude(r => r.Likes)
                .Where(c => c.PostId == postId && c.ParentCommentId == null)
                .OrderBy(c => c.CreatedAt)
                .Select(c => new
                {
                    id = c.Id,
                    content = c.Content,
                    userName = c.User!.Username,
                    userHandle = c.User.Username,
                    userAvatar = c.User.ProfileImageUrl,
                    userId = c.UserId,
                    createdAt = c.CreatedAt.ToString("o"),
                    likeCount = c.Likes.Count,
                    replies = c.Replies
                        .OrderBy(r => r.CreatedAt)
                        .Select(r => new
                        {
                            id = r.Id,
                            content = r.Content,
                            userName = r.User!.Username,
                            userHandle = r.User.Username,
                            userAvatar = r.User.ProfileImageUrl,
                            userId = r.UserId,
                            createdAt = r.CreatedAt.ToString("o"),
                            likeCount = r.Likes.Count,
                            parentCommentId = r.ParentCommentId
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
    }
}