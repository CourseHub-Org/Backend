namespace CourseHub.Domain.Entities;

public sealed class BlacklistedEmail
{
    public string NormalizedEmail { get; set; } = string.Empty;
    public DateTime BlacklistedAtUtc { get; set; }
}
