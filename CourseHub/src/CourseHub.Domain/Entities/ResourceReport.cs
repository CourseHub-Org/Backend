namespace CourseHub.Domain.Entities;

public enum ReportReason { IncorrectContent, Duplicate, Copyright, Inappropriate, BrokenFile, Other }
public enum ReportStatus { Pending, Reviewed, Dismissed, Accepted }

public sealed class ResourceReport
{
    public int Id { get; set; }
    public int ResourceId { get; set; }
    public string ReporterId { get; set; } = string.Empty;
    public ReportReason Reason { get; set; }
    public string Details { get; set; } = string.Empty;
    public ReportStatus Status { get; set; } = ReportStatus.Pending;
    public DateTime CreatedAt { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public Resource Resource { get; set; } = null!;
    public ApplicationUser Reporter { get; set; } = null!;
}
