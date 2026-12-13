namespace Marketplace.Api.Domain;

// A thread is identified by (ad, the two users). One of the two is always the ad owner.
public sealed class ChatMessage
{
    public const int BodyMax = 1000;

    public long Id { get; set; }
    public string Body { get; set; } = "";
    public DateTime SentAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? ReadAtUtc { get; set; }

    public string SenderId { get; set; } = "";
    public AppUser Sender { get; set; } = null!;

    public string ReceiverId { get; set; } = "";
    public AppUser Receiver { get; set; } = null!;

    public int AdId { get; set; }
    public Ad Ad { get; set; } = null!;
}
