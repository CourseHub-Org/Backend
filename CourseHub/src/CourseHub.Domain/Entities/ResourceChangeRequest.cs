using CourseHub.Domain.Enums;

namespace CourseHub.Domain.Entities;

public enum ChangeKind { Upload, DriveLink, Delete }
public enum ChangeStatus { Pending, Processing, Approved, Rejected }

public sealed class ResourceChangeRequest
{
    public int Id { get; set; }
    public ChangeKind Kind { get; set; }
    public ChangeStatus Status { get; set; } = ChangeStatus.Pending;
    public string RequesterId { get; set; } = string.Empty;
    public int SubjectId { get; set; }
    public int? ResourceId { get; set; }
    public int? ParentResourceId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public ResourceCategory Category { get; set; }
    public short? AcademicYear { get; set; }
    public string? FileName { get; set; }
    public string? ContentType { get; set; }
    public string? StoredPath { get; set; }
    public long Length { get; set; }
    public string? ExternalUrl { get; set; }
    public string? RejectionReason { get; set; }
    public string? ReviewedById { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public byte[] Version { get; set; } = [];
    public ApplicationUser Requester { get; set; } = null!;
    public Subject Subject { get; set; } = null!;
}
