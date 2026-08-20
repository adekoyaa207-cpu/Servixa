using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Servixa.Models.Data;
using PayStack.Net;
using System.Text.Json;
using System.Net.Http.Json;

namespace Servixa.Controllers
{
    public class WalletController : BaseController
    {
        private readonly AppDbContext _context;
        private readonly IConfiguration _config;

        public WalletController(AppDbContext context, IConfiguration config) : base(context)
        {
            _context = context;
            _config = config;
        }

        public IActionResult Index()
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return RedirectToAction("Login", "Auth");

            var user = _context.Users.Find(userId);
            var transactions = _context.Transactions

                .Where(t => t.UserId == userId)
                .OrderByDescending(t => t.CreatedAt)
                
                .ToList();

            ViewBag.Balance = user?.WalletBalance ?? 0;
            ViewBag.Transactions = transactions;
            ViewBag.UserRole = HttpContext.Session.GetString("UserRole");
            return View();
        }

        [HttpPost]
        public IActionResult TopUp(decimal amount)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return RedirectToAction("Login", "Auth");

            var user = _context.Users.Find(userId);
            if (user == null) return NotFound();

            if (amount < 100)
            {
                TempData["Error"] = "Minimum top up is ₦100";
                return RedirectToAction("Index");
            }

            var secretKey = _config["Paystack:SecretKey"];
            var api = new PayStackApi(secretKey);

            var response = api.Transactions.Initialize(new TransactionInitializeRequest
            {
                AmountInKobo = (int)(amount * 100), // Paystack uses kobo
                Email = user.Email,
                Reference = $"SERVIXA-{userId}-{DateTime.Now.Ticks}",
                CallbackUrl = $"{Request.Scheme}://{Request.Host}/Wallet/VerifyPayment"
            });

            if (response.Status)
                return Redirect(response.Data.AuthorizationUrl);

            TempData["Error"] = "Payment initialization failed. Try again.";
            return RedirectToAction("Index");
        }

        public IActionResult VerifyPayment(string reference)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return RedirectToAction("Login", "Auth");

            var secretKey = _config["Paystack:SecretKey"];
            var api = new PayStackApi(secretKey);

            var response = api.Transactions.Verify(reference);

            if (response.Status && response.Data.Status == "success")
            {
                decimal amount = response.Data.Amount / 100m; // convert from kobo

                var user = _context.Users.Find(userId);
                if (user != null)
                {
                    user.WalletBalance += amount;

                    _context.Transactions.Add(new Transaction
                    {
                        UserId = userId.Value,
                        Amount = amount,
                        Type = "TopUp",
                        Description = $"Wallet top up of ₦{amount:N0} via Paystack",
                        CreatedAt = DateTime.UtcNow
                    });

                    _context.SaveChanges();
                    TempData["Success"] = $"₦{amount:N0} added to your wallet!";
                }
            }
            else
            {
                TempData["Error"] = "Payment verification failed.";
            }

            return RedirectToAction("Index");
        }

        [HttpPost]
        public IActionResult Withdraw(decimal amount, string bankCode, string bankName, string accountNumber, string accountName)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return RedirectToAction("Login", "Auth");

            var user = _context.Users.Find(userId);
            if (user == null) return NotFound();

            if (amount < 500) { TempData["Error"] = "Minimum withdrawal is ₦500"; return RedirectToAction("Index"); }
            if (user.WalletBalance < amount) { TempData["Error"] = "Insufficient balance"; return RedirectToAction("Index"); }

            user.WalletBalance -= amount;
            var reference = $"WD-{userId}-{DateTime.UtcNow.Ticks}";

            _context.Transactions.Add(new Transaction
            {
                UserId = userId.Value,
                Amount = -amount,
                Type = "Withdrawal",
                Description = $"Withdrawal request [ref: {reference}] — processing",
                WithdrawBankName = bankName,
                WithdrawAccountNumber = accountNumber,
                WithdrawAccountName = accountName,
                CreatedAt = DateTime.UtcNow
            });

            _context.SaveChanges();

            TempData["Success"] = "Withdrawal requested — funds are sent within 24 hours.";
            return RedirectToAction("Index");
        }

        [HttpGet]
        public async Task<IActionResult> GetBanks()
        {
            var secretKey = _config["Paystack:SecretKey"];
            var httpClient = new HttpClient();
            httpClient.DefaultRequestHeaders.Authorization =
                new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", secretKey);

            var response = await httpClient.GetAsync("https://api.paystack.co/bank?country=nigeria");
            var content = await response.Content.ReadAsStringAsync();

            return Content(content, "application/json");
        }

        [HttpGet]
        public async Task<IActionResult> ResolveAccount(string accountNumber, string bankCode)
        {
            var secretKey = _config["Paystack:SecretKey"];
            var httpClient = new HttpClient();
            httpClient.DefaultRequestHeaders.Authorization =
                new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", secretKey);

            var response = await httpClient.GetAsync(
                $"https://api.paystack.co/bank/resolve?account_number={accountNumber}&bank_code={bankCode}");
            var content = await response.Content.ReadAsStringAsync();

            return Content(content, "application/json");
        }
        [HttpPost]
        public IActionResult PayForJob(int jobId, decimal amount)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return RedirectToAction("Login", "Auth");

            var user = _context.Users.Find(userId);
            var job = _context.Jobs.Find(jobId);

            if (user == null || job == null)
            {
                TempData["Error"] = "Invalid request";
                return RedirectToAction("Index");
            }

            if (job.CustomerId != userId)
            {
                TempData["Error"] = "Unauthorized";
                return RedirectToAction("Index");
            }

            if (user.WalletBalance < amount)
            {
                TempData["Error"] = $"Insufficient balance. You need ₦{amount:N0} but have ₦{user.WalletBalance:N0}. Please top up.";
                return RedirectToAction("Index");
            }

            decimal feePercent = GetFeePercent(amount);
            decimal fee = Math.Round(amount * feePercent / 100, 2);
            decimal artisanAmount = amount - fee;

            user.WalletBalance -= amount;
            job.AgreedPrice = amount;
            job.Status = Servixa.Models.Enums.JobStatus.Paid;

            _context.Transactions.Add(new Transaction
            {
                UserId = userId.Value,
                Amount = -amount,
                Type = "Payment",
                Description = $"Payment for Job #{job.Id} — held in escrow (fee: {feePercent}%)",
                CreatedAt = DateTime.UtcNow
            });

            _context.Payments.Add(new Payment
            {
                JobId = jobId,
                Amount = amount,
                Status = Servixa.Models.Enums.PaymentStatus.Held
            });

            _context.Messages.Add(new Message
            {
                SenderId = userId.Value,
                ReceiverId = job.ArtisanId,
                Content = $"💰 I've paid ₦{amount:N0} into escrow. Let's get started!",
                CreatedAt = DateTime.UtcNow,
                IsRead = false
            });

            _context.SaveChanges();

            TempData["Success"] = $"₦{amount:N0} held in escrow. App fee: ₦{fee:N0} ({feePercent}%)";
            return RedirectToAction("Chat", "Message", new { id = job.ArtisanId });
        }

        [HttpPost]
        public IActionResult ReleasePayment(int jobId)
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            if (userId == null) return RedirectToAction("Login", "Auth");

            var job = _context.Jobs.Find(jobId);
            var payment = _context.Payments
                .FirstOrDefault(p => p.JobId == jobId &&
                    p.Status == Servixa.Models.Enums.PaymentStatus.Held);

            if (job == null || payment == null)
            {
                TempData["Error"] = "Payment not found";
                return RedirectToAction("Index");
            }

            if (job.CustomerId != userId)
            {
                TempData["Error"] = "Unauthorized";
                return RedirectToAction("Index");
            }

            decimal feePercent = GetFeePercent(payment.Amount);
            decimal fee = Math.Round(payment.Amount * feePercent / 100, 2);
            decimal artisanAmount = payment.Amount - fee;

            var artisan = _context.Users.Find(job.ArtisanId);
            if (artisan != null)
            {
                artisan.WalletBalance += artisanAmount;

                _context.Transactions.Add(new Transaction
                {
                    UserId = job.ArtisanId,
                    Amount = artisanAmount,
                    Type = "Release",
                    Description = $"Payment released for Job #{job.Id} (fee: {feePercent}%)",
                    CreatedAt = DateTime.UtcNow
                });
            }

            payment.Status = Servixa.Models.Enums.PaymentStatus.Released;
            job.Status = Servixa.Models.Enums.JobStatus.Completed;

            _context.Messages.Add(new Message
            {
                SenderId = userId.Value,
                ReceiverId = job.ArtisanId,
                Content = $"✅ Job confirmed done! ₦{artisanAmount:N0} released to your wallet.",
                CreatedAt = DateTime.UtcNow,
                IsRead = false
            });

            _context.SaveChanges();

            TempData["Success"] = $"₦{artisanAmount:N0} released to artisan!";
            return RedirectToAction("Index");
        }

        private decimal GetFeePercent(decimal amount)
        {
            if (amount < 5000) return 3;
            if (amount <= 50000) return 5;
            return 7;
        }
    }
}