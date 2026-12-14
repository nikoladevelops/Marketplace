using System.Threading.Channels;

namespace Marketplace.Api.Infrastructure.Email;

// Emails are sent in the background, not during the request:
//   - the answer to "forgot password" takes the same time whether an account exists or not (talking to
//     a mail server takes seconds, so waiting for it would tell who is registered);
//   - a slow or broken mail server does not hold requests open.
// The queue has a fixed size: if the mail server is down for long, new emails are dropped (and logged)
// instead of filling the memory.
public sealed class EmailOutbox(IMailer mailer, ILogger<EmailOutbox> logger) : BackgroundService
{
    private readonly Channel<EmailMessage> _queue = Channel.CreateBounded<EmailMessage>(
        new BoundedChannelOptions(1_000) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true });

    public void Enqueue(EmailMessage message)
    {
        if (!_queue.Writer.TryWrite(message))
        {
            logger.LogError("The email queue is full; an email to {To} was dropped. Is the mail server reachable?", Mask(message.To));
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (EmailMessage message in _queue.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                await mailer.SendAsync(message, stoppingToken);
                logger.LogInformation("Sent \"{Subject}\" to {To}", message.Subject, Mask(message.To));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Could not send \"{Subject}\" to {To}", message.Subject, Mask(message.To));
            }
        }
    }

    // Logs must not collect email addresses: "a•••@example.com".
    private static string Mask(string email) => email.IndexOf('@') is > 0 and var at ? $"{email[0]}•••{email[at..]}" : "•••";
}
