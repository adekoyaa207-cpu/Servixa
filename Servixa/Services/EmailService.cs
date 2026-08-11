using MailKit.Net.Smtp;
using MimeKit;
using Microsoft.Extensions.Configuration;
namespace Servixa.Services
{
    public class EmailService
    {
    private readonly IConfiguration _config;
    public EmailService(IConfiguration config) { _config = config; }

    public async Task SendOtpAsync(string toEmail, string otp)
    {
        var from = _config["EmailSettings:From"] ?? "";
        var password = _config["EmailSettings:Password"] ?? "";
        var host = _config["EmailSettings:Host"] ?? "smtp.gmail.com";
        var port = int.Parse(_config["EmailSettings:Port"] ?? "587");

        var message = new MimeMessage();
        message.From.Add(MailboxAddress.Parse(from));
        message.To.Add(MailboxAddress.Parse(toEmail));
            message.Subject = "Verify your Servixa account";
            message.Subject = "Your login code";
        message.Body = new TextPart("html")

        {
            Text = $"<h2>Your verification code is: <strong>{otp}</strong></h2><p>This code expires in 10 minutes.</p>"
        };

        using var smtp = new SmtpClient();
            await smtp.ConnectAsync(host, port, MailKit.Security.SecureSocketOptions.SslOnConnect);
            await smtp.AuthenticateAsync(from, password);
        await smtp.SendAsync(message);
        await smtp.DisconnectAsync(true);
    }
        public async Task SendAppealAsync(string userEmail, string userName, string reason)
        {
            var from = _config["EmailSettings:From"] ?? "";
            var password = _config["EmailSettings:Password"] ?? "";
            var host = _config["EmailSettings:Host"] ?? "smtp.gmail.com";
            var port = int.Parse(_config["EmailSettings:Port"] ?? "587");

            var message = new MimeMessage();
            message.From.Add(MailboxAddress.Parse(from));
            message.To.Add(MailboxAddress.Parse(from)); // sends to yourself (support inbox)
            message.Subject = $"Ban Appeal from {userName} ({userEmail})";
            message.Body = new TextPart("html")
            {
                Text = $@"
                <h2>Ban Appeal</h2>
                <p><strong>User:</strong> {userName}</p>
                <p><strong>Email:</strong> {userEmail}</p>
                <p><strong>Reason:</strong></p>
                <p>{System.Net.WebUtility.HtmlEncode(reason)}</p>
            "
            };

            using var smtp = new SmtpClient();
            await smtp.ConnectAsync(host, port, MailKit.Security.SecureSocketOptions.SslOnConnect);
            await smtp.AuthenticateAsync(from, password);
            await smtp.SendAsync(message);
            await smtp.DisconnectAsync(true);
        }
        public async Task SendBannedEmailAsync(string toEmail, string userName, string reason)
        {
            var from = _config["EmailSettings:From"] ?? "";
            var password = _config["EmailSettings:Password"] ?? "";
            var host = _config["EmailSettings:Host"] ?? "smtp.gmail.com";
            var port = int.Parse(_config["EmailSettings:Port"] ?? "587");

            var message = new MimeMessage();
            message.From.Add(MailboxAddress.Parse(from));
            message.To.Add(MailboxAddress.Parse(toEmail));
            message.Subject = "Your Servixa account has been suspended";
            message.Body = new TextPart("html")
            {
                Text = $@"
            <h2>Account Suspended</h2>
            <p>Hi {userName},</p>
            <p>Your Servixa account has been suspended for the following reason:</p>
            <p><strong>{System.Net.WebUtility.HtmlEncode(reason)}</strong></p>
            <p>If you believe this was a mistake, you can submit an appeal from your account.</p>
        "
            };

            using var smtp = new SmtpClient();
            await smtp.ConnectAsync(host, port, MailKit.Security.SecureSocketOptions.SslOnConnect);
            await smtp.AuthenticateAsync(from, password);
            await smtp.SendAsync(message);
            await smtp.DisconnectAsync(true);
        }

        public async Task SendUnbannedEmailAsync(string toEmail, string userName)
        {
            var from = _config["EmailSettings:From"] ?? "";
            var password = _config["EmailSettings:Password"] ?? "";
            var host = _config["EmailSettings:Host"] ?? "smtp.gmail.com";
            var port = int.Parse(_config["EmailSettings:Port"] ?? "587");

            var message = new MimeMessage();
            message.From.Add(MailboxAddress.Parse(from));
            message.To.Add(MailboxAddress.Parse(toEmail));
            message.Subject = "Your Servixa account has been restored";
            message.Body = new TextPart("html")
            {
                Text = $@"
            <h2>Account Restored</h2>
            <p>Hi {userName},</p>
            <p>Good news — your appeal was reviewed and your Servixa account has been reinstated. You can now log in and use the platform as normal.</p>
        "
            };

            using var smtp = new SmtpClient();
            await smtp.ConnectAsync(host, port, MailKit.Security.SecureSocketOptions.SslOnConnect);
            await smtp.AuthenticateAsync(from, password);
            await smtp.SendAsync(message);
            await smtp.DisconnectAsync(true);
        }

        public async Task SendAppealDeniedEmailAsync(string toEmail, string userName)
        {
            var from = _config["EmailSettings:From"] ?? "";
            var password = _config["EmailSettings:Password"] ?? "";
            var host = _config["EmailSettings:Host"] ?? "smtp.gmail.com";
            var port = int.Parse(_config["EmailSettings:Port"] ?? "587");

            var message = new MimeMessage();
            message.From.Add(MailboxAddress.Parse(from));
            message.To.Add(MailboxAddress.Parse(toEmail));
            message.Subject = "Update on your Servixa account appeal";
            message.Body = new TextPart("html")
            {
                Text = $@"
            <h2>Appeal Reviewed</h2>
            <p>Hi {userName},</p>
            <p>We've reviewed your appeal and, after careful consideration, your account will remain suspended. This decision is final.</p>
        "
            };

            using var smtp = new SmtpClient();
            await smtp.ConnectAsync(host, port, MailKit.Security.SecureSocketOptions.SslOnConnect);
            await smtp.AuthenticateAsync(from, password);
            await smtp.SendAsync(message);
            await smtp.DisconnectAsync(true);
        }
    }
    }  