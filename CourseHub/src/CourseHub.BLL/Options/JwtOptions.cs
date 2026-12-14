using System.ComponentModel.DataAnnotations;

namespace CourseHub.BLL.Options;

public sealed class JwtOptions
{
    public const string SectionName = "Jwt";
    [Required] public string Issuer { get; init; } = "CourseHub";
    [Required] public string Audience { get; init; } = "CourseHub.Client";
    [Required, MinLength(32)] public string Key { get; init; } = string.Empty;
    [Range(1, 60)] public int AccessTokenMinutes { get; init; } = 15;
    [Range(1, 30)] public int RefreshTokenDays { get; init; } = 7;
}
