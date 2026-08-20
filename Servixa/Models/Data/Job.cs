using Servixa.Models.Enums;

namespace Servixa.Models.Data
{
    public class Job
    {
        public int Id { get; set; }
        public int CustomerId { get; set; }
        public User? Customer { get; set; }
        public int ArtisanId { get; set; }
        public User? Artisan { get; set; }
        public string Description { get; set; } = "";

        public decimal AgreedPrice { get; set; }   // ✅ MUST EXIST
        public JobStatus Status { get; set; }      // ✅ ENUM

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow; // ✅ MUST EXIST
    }
}