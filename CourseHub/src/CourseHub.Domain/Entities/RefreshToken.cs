namespace CourseHub.Domain.Entities;

public sealed class RefreshToken
{
    public string UserId { get; set; } = string.Empty;
    public string TokenHash { get; set; } = string.Empty;
    public string? PreviousTokenHash { get; set; }
    public long? PreviousTokenGraceExpiresAtTicks { get; set; }
    public long ExpiresAtTicks { get; set; }
    public string? ProtectedCurrentToken { get; set; }
    public ApplicationUser User { get; set; } = null!;
}
