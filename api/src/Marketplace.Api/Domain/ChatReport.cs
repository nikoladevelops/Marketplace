namespace Marketplace.Api.Domain;

// A user reports the chat thread they have with someone. One report per reporter per thread.
public sealed class ChatReport
{
    public const int DescriptionMin = 20, DescriptionMax = 500;

    public int Id { get; set; }

    public string ReporterId { get; set; } = "";
    public AppUser Reporter { get; set; } = null!;

    public string ReportedUserId { get; set; } = "";
    public AppUser ReportedUser { get; set; } = null!;

    public int AdId { get; set; }
    public Ad Ad { get; set; } = null!;

    public ReportReason Reason { get; set; }
    public string Description { get; set; } = "";
    public ReportStatus Status { get; set; } = ReportStatus.Pending;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public string? ReviewedByAdminId { get; set; }
    public AppUser? ReviewedByAdmin { get; set; }
    public DateTime? ReviewedAtUtc { get; set; }
    public ReportAction? ActionTaken { get; set; }
}

public enum ReportReason { Spam, Harassment, Scam, InappropriateContent, Other }

public enum ReportStatus { Pending, Resolved }

public enum ReportAction { Dismissed, Banned }
