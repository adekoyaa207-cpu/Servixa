namespace Servixa.Models.Data;

public class Appeal
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public User? User { get; set; }
    public string Reason { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string Status { get; set; } = "Pending"; // "Pending", "Approved", "Denied"
    public DateTime? ResolvedAt { get; set; }
}