using Microsoft.Extensions.Configuration;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Servixa.Services
{
    public class EmailService
    {
        private readonly IConfiguration _config;
        private static readonly HttpClient _httpClient = new HttpClient();

        public EmailService(IConfiguration config) { _config = config; }

        private async Task SendViaResendAsync(string toEmail, string subject, string htmlBody)
        {
            var apiKey = _config["Resend:ApiKey"] ?? "";
            var from = _config["Resend:From"] ?? "onboarding@resend.dev";

            var payload = new
            {
                from = from,
                to = new[] { toEmail },
                subject = subject,
                html = htmlBody
            };

            var request = new HttpRequestMessage(HttpMethod.Post, "https://api.resend.com/emails");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
            request.Content = JsonContent.Create(payload);

            var response = await _httpClient.SendAsync(request);

            if (!response.IsSuccessStatusCode)
            {
                var errorBody = await response.Content.ReadAsStringAsync();
                throw new Exception($"Resend email failed ({response.StatusCode}): {errorBody}");
            }
        }

        public async Task SendOtpAsync(string toEmail, string otp)
        {
            var html = $"<h2>Your verification code is: <strong>{otp}</strong></h2><p>This code expires in 10 minutes.</p>";
            await SendViaResendAsync(toEmail, "Your login code", html);
        }

        public async Task SendAppealAsync(string userEmail, string userName, string reason)
        {
            var supportInbox = _config["Resend:From"] ?? "onboarding@resend.dev";
            var html = $@"
                <h2>Ban Appeal</h2>
                <p><strong>User:</strong> {userName}</p>
                <p><strong>Email:</strong> {userEmail}</p>
                <p><strong>Reason:</strong></p>
                <p>{System.Net.WebUtility.HtmlEncode(reason)}</p>
            ";
            await SendViaResendAsync(supportInbox, $"Ban Appeal from {userName} ({userEmail})", html);
        }

        public async Task SendBannedEmailAsync(string toEmail, string userName, string reason)
        {
            var html = $@"
                <h2>Account Suspended</h2>
                <p>Hi {userName},</p>
                <p>Your Servixa account has been suspended for the following reason:</p>
                <p><strong>{System.Net.WebUtility.HtmlEncode(reason)}</strong></p>
                <p>If you believe this was a mistake, you can submit an appeal from your account.</p>
            ";
            await SendViaResendAsync(toEmail, "Your Servixa account has been suspended", html);
        }

        public async Task SendUnbannedEmailAsync(string toEmail, string userName)
        {
            var html = $@"
                <h2>Account Restored</h2>
                <p>Hi {userName},</p>
                <p>Good news — your appeal was reviewed and your Servixa account has been reinstated. You can now log in and use the platform as normal.</p>
            ";
            await SendViaResendAsync(toEmail, "Your Servixa account has been restored", html);
        }

        public async Task SendAppealDeniedEmailAsync(string toEmail, string userName)
        {
            var html = $@"
                <h2>Appeal Reviewed</h2>
                <p>Hi {userName},</p>
                <p>We've reviewed your appeal and, after careful consideration, your account will remain suspended. This decision is final.</p>
            ";
            await SendViaResendAsync(toEmail, "Update on your Servixa account appeal", html);
        }
    }
}