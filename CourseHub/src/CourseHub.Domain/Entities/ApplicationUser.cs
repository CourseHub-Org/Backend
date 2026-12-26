using Microsoft.AspNetCore.Identity;

namespace CourseHub.Domain.Entities;

public sealed class ApplicationUser : IdentityUser
{
    public string FullName { get; set; } = string.Empty;
    public string? StudentCode { get; set; }
    public short? EnrollmentYear { get; set; }
    public int? SpecializationId { get; set; }
    public bool IsActive { get; set; } = true;
    public int AcceptedReportCount { get; set; }
    public bool IsBanned { get; set; }
    public bool IsIpBanned { get; set; }
    public string? LastKnownIpAddress { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? LastLoginAtUtc { get; set; }
    public DateTime? LastInactivityReminderAtUtc { get; set; }
    public Specialization? Specialization { get; set; }
    public ICollection<Resource> UploadedResources { get; set; } = new List<Resource>();
}


