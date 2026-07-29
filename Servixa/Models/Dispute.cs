using Servixa.Models.Enums;
namespace Servixa.Models.Data
{
    public class Dispute
    {
        public int Id { get; set; }
        public int JobId { get; set; }
        public string Reason { get; set; } = "";
        public DisputeStatus Status { get; set; }
        public ResolutionType? ResolutionType { get; set; }
        public Job? Job { get; set; }
        public string Resolution { get; set; } = string.Empty;

    }
}
