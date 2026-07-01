namespace Servixa.Models.Data;

public class Rating
{
    public int Id { get; set; }
    public int JobId { get; set; }
    public int ArtisanId { get; set; }
    public int CustomerId { get; set; }
    public int Stars { get; set; }
    public string Review { get; set; } = "";
    public DateTime CreatedAt { get; set; }
}