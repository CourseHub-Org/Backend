using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using CourseHub.BLL.Abstractions;
using CourseHub.BLL.Options;
using CourseHub.Domain.Entities;
using CourseHub.Domain.Helpers;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace CourseHub.Services;

public sealed class JwtTokenService(IOptions<JwtOptions> options, TimeProvider timeProvider) : ITokenService
{
    public string CreateAccessToken(ApplicationUser user, string role, out DateTime expiresAtUtc, TimeSpan? lifetime = null)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        expiresAtUtc = now.Add(lifetime ?? TimeSpan.FromMinutes(options.Value.AccessTokenMinutes));
        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.Id),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
            new Claim("sst", user.SecurityStamp ?? string.Empty),
            new Claim(JwtRegisteredClaimNames.Email, user.Email ?? string.Empty),
            new Claim(JwtRegisteredClaimNames.Name, user.FullName),
            new Claim("role", role),
            new Claim("enrollment_year", user.EnrollmentYear?.ToString() ?? string.Empty),
            new Claim("suggested_level", user.EnrollmentYear is null ? string.Empty : AcademicLevelHelper.GetLevel(user.EnrollmentYear.Value, now).ToString())
        };
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(options.Value.Key));
        var token = new JwtSecurityToken(options.Value.Issuer, options.Value.Audience, claims, now, expiresAtUtc,
            new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    public (string Raw, string Hash) CreateRefreshToken()
    {
        var raw = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        return (raw, Hash(raw));
    }

    public string Hash(string raw) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw))).ToLowerInvariant();
}

