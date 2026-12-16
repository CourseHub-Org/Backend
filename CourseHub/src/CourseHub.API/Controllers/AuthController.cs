using CourseHub.BLL.Abstractions;
using CourseHub.BLL.DTOs.Auth;
using CourseHub.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CourseHub.Controllers;

[Route("api/auth")]
public sealed class AuthController(IAuthService auth, ICurrentUser currentUser, IConfiguration configuration, IWebHostEnvironment environment) : ApiControllerBase
{
    private const string CookieName = "refreshToken";
    private readonly SameSiteMode _sameSite = Enum.TryParse<SameSiteMode>(configuration["Auth:CookieSameSite"], true, out var mode) ? mode : SameSiteMode.Lax;

    [AllowAnonymous, EnableRateLimiting("auth"), HttpPost("register")]
    public async Task<IActionResult> Register(RegisterRequest request, CancellationToken ct) =>
        Handle(await auth.RegisterAsync(request, ct), user => Envelope(user, StatusCodes.Status201Created));

    [AllowAnonymous, EnableRateLimiting("auth"), HttpPost("login")]
    public async Task<IActionResult> Login(LoginRequest request, CancellationToken ct)
    {
        var result = await auth.LoginAsync(request, HttpContext.Connection.RemoteIpAddress?.ToString(), ct);
        return Handle(result, session =>
        {
            WriteCookie(session.RefreshToken, session.RefreshExpiresAtUtc);
            return Envelope(session.Response);
        });
    }

    [AllowAnonymous, EnableRateLimiting("auth"), HttpPost("refresh")]
    public async Task<IActionResult> Refresh(CancellationToken ct)
    {
        var result = await auth.RefreshAsync(Request.Cookies[CookieName], ct);
        return Handle(result, session =>
        {
            WriteCookie(session.RefreshToken, session.RefreshExpiresAtUtc);
            return Envelope(session.Response);
        });
    }

    [Authorize, HttpPost("logout")]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        var result = await auth.LogoutAsync(currentUser.UserId!, ct);
        Response.Cookies.Delete(CookieName, new CookieOptions { Path = "/api/auth", SameSite = _sameSite, Secure = !environment.IsDevelopment(), HttpOnly = true });
        return Handle(result);
    }

    [Authorize, EnableRateLimiting("auth"), HttpPost("change-password")]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest request, CancellationToken ct) =>
        Handle(await auth.ChangePasswordAsync(currentUser.UserId!, request, ct));

    [Authorize, HttpGet("me")]
    public async Task<IActionResult> Me(CancellationToken ct) =>
        Handle(await auth.MeAsync(currentUser.UserId!, ct), user => Envelope(user));

    private void WriteCookie(string token, DateTime expires) => Response.Cookies.Append(CookieName, token, new CookieOptions
    {
        HttpOnly = true,
        Secure = !environment.IsDevelopment() || Request.IsHttps,
        SameSite = _sameSite,
        Path = "/api/auth",
        Expires = new DateTimeOffset(DateTime.SpecifyKind(expires, DateTimeKind.Utc)),
        IsEssential = true
    });
}


