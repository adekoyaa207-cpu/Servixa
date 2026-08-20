namespace Servixa.Models.Data
{
    public class Post
    {
        public int Id { get; set; }

        public int UserId { get; set; }
        public User? User { get; set; }

        public string Content { get; set; } = string.Empty;

        public List<Comment> Comments { get; set; } = new();
        public List<Like> Likes { get; set; } = new();
        public List<PostTag> PostTags { get; set; } = new();
        public string ImageUrl { get; set; } = string.Empty;
        public string Caption { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        // ── New settings ──
        public string Location { get; set; } = string.Empty;
        public bool CommentsDisabled { get; set; } = false;
        public bool HideLikeCount { get; set; } = false;
        public string VideoUrl { get; set; } = "";
    }
}