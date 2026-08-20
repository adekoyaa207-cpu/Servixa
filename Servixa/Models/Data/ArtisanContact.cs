namespace Servixa.Models.Data;

public class ArtisanContact
{
    public int Id { get; set; }
    public int CustomerId { get; set; }
    public User? Customer { get; set; }
    public int ArtisanId { get; set; }
    public User? Artisan { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public bool IsPinned { get; set; } = false;

}