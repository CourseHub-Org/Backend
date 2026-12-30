namespace CourseHub.Domain.Entities;

public sealed class ProfileChangeRequest
{
    public int Id { get; set; }
    public string UserId { get; set; } = string.Empty;
    public string PreviousFullName { get; set; } = string.Empty;
    public string? PreviousStudentCode { get; set; }
    public int? PreviousSpecializationId { get; set; }
    public string? RequestedFullName { get; set; }
    public string? RequestedStudentCode { get; set; }
    public int? RequestedSpecializationId { get; set; }
    public ChangeStatus Status { get; set; } = ChangeStatus.Pending;
    public string? ReviewedById { get; set; }
    public string? RejectionReason { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? ReviewedAtUtc { get; set; }
    public ApplicationUser User { get; set; } = null!;
    public ApplicationUser? ReviewedBy { get; set; }
    public Specialization? PreviousSpecialization { get; set; }
    public Specialization? RequestedSpecialization { get; set; }
}
