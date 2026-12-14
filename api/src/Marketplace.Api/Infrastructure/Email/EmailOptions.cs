namespace Marketplace.Api.Infrastructure.Email;

// Where emails go out (section "Email", e.g. Email__SmtpHost in .env). Without SmtpHost, SiteUrl and From
// the site sends no email, and "forgot password" says that it is not set up.
public sealed class EmailOptions
{
    public string? SmtpHost { get; set; }
    public int SmtpPort { get; set; } = 587;
    public string? UserName { get; set; }
    public string? Password { get; set; }

    // Auto (the server decides, usually STARTTLS on 587 and TLS on 465), StartTls, SslOnConnect or
    // None (only for a local test server such as Mailpit).
    public string Security { get; set; } = "Auto";

    // Sender, e.g. "Marketplace <no-reply@market.example.com>".
    public string? From { get; set; }

    // The web app's address, e.g. https://market.example.com. Links in emails are built from this
    // setting, never from the request: a forged Host header must not send people to another site
    // with their reset token ("password reset poisoning").
    public string? SiteUrl { get; set; }

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(SmtpHost) && !string.IsNullOrWhiteSpace(From)
        && Uri.TryCreate(SiteUrl, UriKind.Absolute, out Uri? site) && site.Scheme is "http" or "https";

    public string Link(string pathAndQuery) => $"{SiteUrl!.TrimEnd('/')}{pathAndQuery}";
}
