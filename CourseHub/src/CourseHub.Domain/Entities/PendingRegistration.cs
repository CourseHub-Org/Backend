namespace CourseHub.Domain.Entities;

/// <summary>
/// Temporary registration details kept only while the email OTP is pending.
/// This record is not an Identity user and has no application role or password.
/// </summary>
public sealed class PendingRegistration
{
    public string Email { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string StudentCode { get; set; } = string.Empty;
    public short EnrollmentYear { get; set; }
    public int? SpecializationId { get; set; }
    public string VerificationCodeHash { get; set; } = string.Empty;
    public DateTime VerificationCodeExpiresAtUtc { get; set; }
    public int VerificationAttempts { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public string? LastKnownIpAddress { get; set; }
}
