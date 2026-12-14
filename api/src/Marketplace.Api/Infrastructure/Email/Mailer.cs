using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace Marketplace.Api.Infrastructure.Email;

public sealed record EmailMessage(string To, string Subject, string Text, string Html);

// Hands one email to a mail server. Tests replace it with one that keeps the emails in memory.
public interface IMailer
{
    Task SendAsync(EmailMessage message, CancellationToken ct);
}

public sealed class SmtpMailer(IOptions<EmailOptions> options) : IMailer
{
    public async Task SendAsync(EmailMessage message, CancellationToken ct)
    {
        EmailOptions o = options.Value;

        var mime = new MimeMessage();
        mime.From.Add(MailboxAddress.Parse(o.From!));
        mime.To.Add(MailboxAddress.Parse(message.To));
        mime.Subject = message.Subject;
        mime.Body = new BodyBuilder { TextBody = message.Text, HtmlBody = message.Html }.ToMessageBody();

        SecureSocketOptions security = o.Security.ToLowerInvariant() switch
        {
            "none" => SecureSocketOptions.None,
            "starttls" => SecureSocketOptions.StartTls,
            "sslonconnect" => SecureSocketOptions.SslOnConnect,
            _ => SecureSocketOptions.Auto,
        };

        using var smtp = new SmtpClient { Timeout = 30_000 };
        await smtp.ConnectAsync(o.SmtpHost!, o.SmtpPort, security, ct);

        if (!string.IsNullOrEmpty(o.UserName))
        {
            await smtp.AuthenticateAsync(o.UserName, o.Password ?? "", ct);
        }

        await smtp.SendAsync(new SendRequest(mime), ct);
        await smtp.DisconnectAsync(quit: true, ct);
    }
}
