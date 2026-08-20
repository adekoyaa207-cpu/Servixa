namespace Servixa.Models.Data
{
    public class Transaction
    {
        public int Id { get; set; }
        public int UserId { get; set; }
        public User? User { get; set; }
        public decimal Amount { get; set; }
        public string Type { get; set; } = ""; // "TopUp", "Payment", "Release", "Fee"
        public string Description { get; set; } = "";
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public string? WithdrawBankName { get; set; }
        public string? WithdrawAccountNumber { get; set; }
        public string? WithdrawAccountName { get; set; }
    }
}