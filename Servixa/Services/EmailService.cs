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
        await smtp.ConnectAsync(host, port, false);
        await smtp.AuthenticateAsync(from, password);
        await smtp.SendAsync(message);
        await smtp.DisconnectAsync(true);
    }
}
    }  