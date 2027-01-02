using System.ComponentModel.DataAnnotations;

namespace CourseHub.BLL.Options;

public sealed class JwtOptions
{
    public const string SectionName = "Jwt";
    [Required] public string Issuer { get; init; } = "CourseHub";
    [Required] public string Audience { get; init; } = "CourseHub.Client";
    [Required, MinLength(32)] public string Key { get; init; } = string.Empty;
    [Range(1, 120)] public int AccessTokenMinutes { get; init; } = 120;
    [Range(1, 365)] public int RememberMeAccessTokenDays { get; init; } = 30;
    [Range(1, 365)] public int RefreshTokenDays { get; init; } = 7;
    [Range(1, 365)] public int RememberMeRefreshTokenDays { get; init; } = 30;
}
