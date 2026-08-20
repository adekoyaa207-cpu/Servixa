namespace Servixa.Models.Data;

public class Message
{
    public int Id { get; set; }
    public string Content { get; set; } = string.Empty;
    public int SenderId { get; set; }
    public User? Sender { get; set; }
    public int ReceiverId { get; set; }
    public User? Receiver { get; set; }
    public bool IsFlagged { get; set; } = false;
    public string FlagReason { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public bool IsRead { get; set; } = false;
    public bool IsBookingRequest { get; set; } = false;
    public int? ReplyToId { get; set; }
    public Message? ReplyTo { get; set; }
    public string Reaction { get; set; } = "";
    public string? ImageUrl { get; set; } = "";
    public bool IsPinned { get; set; } = false;
    public bool IsDeleted { get; set; } = false;
    public int? SharedPostId { get; set; }
    public Post? SharedPost { get; set; }
    public int? JobId { get; set; }
    public Job? Job { get; set; }
    public bool IsForwarded { get; set; } = false;
}