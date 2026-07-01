using Servixa.Models.Enums;
namespace Servixa.Models.Data
{
    public class Payment
    {
        public int Id { get; set; }
        public int JobId { get; set; }
        public Job? Job { get; set; }
        public decimal Amount { get; set; }
        public PaymentStatus Status { get; set; }
    }
}
