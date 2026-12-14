using System.Collections.Concurrent;
using Marketplace.Api.Infrastructure.Email;

namespace Marketplace.Api.IntegrationTests.Infrastructure;

// Keeps the emails the API sends, instead of talking to a mail server.
public sealed class FakeMailer : IMailer
{
    private readonly ConcurrentQueue<EmailMessage> _sent = new();

    public IReadOnlyList<EmailMessage> SentTo(string address) =>
        _sent.Where(m => string.Equals(m.To, address, StringComparison.OrdinalIgnoreCase)).ToList();

    public Task SendAsync(EmailMessage message, CancellationToken ct)
    {
        _sent.Enqueue(message);
        return Task.CompletedTask;
    }

    // Emails leave through a background queue: wait a moment for one to arrive.
    public async Task<EmailMessage> WaitForAsync(string address, int count = 1)
    {
        for (int i = 0; i < 100; i++)
        {
            var sent = SentTo(address);

            if (sent.Count >= count)
            {
                return sent[count - 1];
            }

            await Task.Delay(20);
        }

        throw new TimeoutException($"No email number {count} to {address} arrived.");
    }
}
