using CourseHub.Domain.Enums;

namespace CourseHub.Domain.Entities;

public sealed class Resource
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public ResourceCategory Category { get; set; }
    public short? AcademicYear { get; set; }
    public string OriginalFileName { get; set; } = string.Empty;
    public string StoredFileName { get; set; } = string.Empty;
    public string ContentType { get; set; } = "application/pdf";
    public long FileSize { get; set; }
    public string ContentHash { get; set; } = string.Empty;
    public DateTime UploadedAt { get; set; }
    public string UploadedById { get; set; } = string.Empty;
    public int SubjectId { get; set; }
    public ApplicationUser UploadedBy { get; set; } = null!;
    public Subject Subject { get; set; } = null!;
}
