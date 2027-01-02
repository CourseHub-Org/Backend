using CourseHub.BLL.Abstractions;
using CourseHub.BLL.DTOs.Auth;
using CourseHub.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Google.Apis.Auth;

namespace CourseHub.Controllers;

[Route("api/auth")]
public sealed class AuthController(IAuthService auth, ICurrentUser currentUser, IConfiguration configuration, IWebHostEnvironment environment) : ApiControllerBase
{
    private const string CookieName = "refreshToken";
    // GitHub Pages and the API are different sites, so production auth cookies
    // must be sent on cross-site fetch requests. Keep local HTTP development on Lax.
    private readonly SameSiteMode _sameSite = environment.IsDevelopment()
        ? (Enum.TryParse<SameSiteMode>(configuration["Auth:CookieSameSite"], true, out var mode) ? mode : SameSiteMode.Lax)
        : SameSiteMode.None;

    [AllowAnonymous, EnableRateLimiting("auth"), HttpPost("register")]
    public async Task<IActionResult> Register(RegisterRequest request, CancellationToken ct) =>
        Handle(await auth.RegisterAsync(request, HttpContext.Connection.RemoteIpAddress?.ToString(), ct), outcome => Envelope(outcome));

    [AllowAnonymous, EnableRateLimiting("auth"), HttpPost("register/verify")]
    public async Task<IActionResult> VerifyRegistrationEmail(RegistrationEmailCodeRequest request, CancellationToken ct) =>
        Handle(await auth.VerifyRegistrationEmailAsync(request, HttpContext.Connection.RemoteIpAddress?.ToString(), ct), session =>
        {
            WriteCookie(session);
            return Envelope(session.Response);
        });

    [AllowAnonymous, EnableRateLimiting("auth"), HttpPost("register/resend")]
    public async Task<IActionResult> ResendRegistrationEmailCode(RegistrationEmailRequest request, CancellationToken ct) =>
        Handle(await auth.ResendRegistrationEmailCodeAsync(request, HttpContext.Connection.RemoteIpAddress?.ToString(), ct), outcome => Envelope(outcome));

    [AllowAnonymous, EnableRateLimiting("auth"), HttpPost("forgot-password")]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordRequest request, CancellationToken ct) =>
        Handle(await auth.ForgotPasswordAsync(request, HttpContext.Connection.RemoteIpAddress?.ToString(), ct), outcome => Envelope(outcome));

    [AllowAnonymous, EnableRateLimiting("auth"), HttpPost("reset-password")]
    public async Task<IActionResult> ResetPassword(ResetPasswordRequest request, CancellationToken ct) =>
        Handle(await auth.ResetPasswordAsync(request, HttpContext.Connection.RemoteIpAddress?.ToString(), ct));

    [AllowAnonymous, EnableRateLimiting("auth"), HttpPost("login")]
    public async Task<IActionResult> Login(LoginRequest request, CancellationToken ct)
    {
        var result = await auth.LoginAsync(request, HttpContext.Connection.RemoteIpAddress?.ToString(), ct);
        return Handle(result, session =>
        {
            WriteCookie(session);
            return Envelope(session.Response);
        });
    }

    [AllowAnonymous, EnableRateLimiting("auth"), HttpPost("google")]
    public async Task<IActionResult> GoogleLogin(GoogleSignInRequest request, CancellationToken ct)
    {
        if (!IsGoogleConfigured()) return GoogleNotConfigured();
        var identity = await ValidateGoogleIdentityAsync(request.IdToken);
        if (identity is null) return InvalidGoogleToken();

        return Handle(await auth.GoogleLoginAsync(identity, HttpContext.Connection.RemoteIpAddress?.ToString(), ct, request.RememberMe), outcome =>
        {
            if (outcome.RegistrationRequired)
                return Envelope(new { registrationRequired = true, email = outcome.Email, fullName = outcome.FullName });

            var session = outcome.Session!;
            WriteCookie(session);
            return Envelope(session.Response);
        });
    }

    [AllowAnonymous, EnableRateLimiting("auth"), HttpPost("google/register")]
    public async Task<IActionResult> CompleteGoogleRegistration(GoogleStudentRegistrationRequest request, CancellationToken ct)
    {
        if (!IsGoogleConfigured()) return GoogleNotConfigured();
        var identity = await ValidateGoogleIdentityAsync(request.IdToken);
        if (identity is null) return InvalidGoogleToken();

        var result = await auth.CompleteGoogleRegistrationAsync(identity,
            new GoogleStudentProfileRequest(request.StudentCode, request.EnrollmentYear, request.SpecializationId),
            HttpContext.Connection.RemoteIpAddress?.ToString(), ct, request.RememberMe);
        return Handle(result, session =>
        {
            WriteCookie(session);
            return Envelope(session.Response);
        });
    }

    [AllowAnonymous, EnableRateLimiting("auth"), HttpPost("refresh")]
    public async Task<IActionResult> Refresh(CancellationToken ct)
    {
        var result = await auth.RefreshAsync(Request.Cookies[CookieName], ct);
        return Handle(result, session =>
        {
            WriteCookie(session);
            return Envelope(session.Response);
        });
    }

    [Authorize, HttpPost("logout")]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        var result = await auth.LogoutAsync(currentUser.UserId!, Request.Cookies[CookieName], ct);
        var secure = !environment.IsDevelopment() || Request.IsHttps;
        var cookieOptions = new CookieOptions { Path = "/api/auth", SameSite = _sameSite, Secure = secure, HttpOnly = true };
        if (secure && _sameSite == SameSiteMode.None) cookieOptions.Extensions.Add("Partitioned");
        Response.Cookies.Delete(CookieName, cookieOptions);
        return Handle(result);
    }

    [Authorize, EnableRateLimiting("auth"), HttpPost("change-password")]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest request, CancellationToken ct) =>
        Handle(await auth.ChangePasswordAsync(currentUser.UserId!, request, ct));

    [Authorize, HttpGet("me")]
    public async Task<IActionResult> Me(CancellationToken ct) =>
        Handle(await auth.MeAsync(currentUser.UserId!, ct), user => Envelope(user));

    private async Task<GoogleIdentity?> ValidateGoogleIdentityAsync(string idToken)
    {
        var clientId = configuration["Google:ClientId"];
        if (string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(idToken)) return null;

        try
        {
            var payload = await GoogleJsonWebSignature.ValidateAsync(idToken,
                new GoogleJsonWebSignature.ValidationSettings { Audience = [clientId] });
            var email = payload.Email?.Trim().ToLowerInvariant();
            var isAuthoritativeEmail = email?.EndsWith("@gmail.com", StringComparison.OrdinalIgnoreCase) == true
                || !string.IsNullOrWhiteSpace(payload.HostedDomain);
            if (string.IsNullOrWhiteSpace(payload.Subject) || string.IsNullOrWhiteSpace(email)
                || !payload.EmailVerified || !isAuthoritativeEmail) return null;

            var fullName = string.IsNullOrWhiteSpace(payload.Name) ? email.Split('@')[0] : payload.Name.Trim();
            return new GoogleIdentity(payload.Subject, email, fullName);
        }
        catch (InvalidJwtException)
        {
            return null;
        }
    }

    private bool IsGoogleConfigured() => !string.IsNullOrWhiteSpace(configuration["Google:ClientId"]);

    private IActionResult GoogleNotConfigured() => StatusCode(StatusCodes.Status503ServiceUnavailable,
        new ApiResponse<object>(false, null, new ApiError("google_not_configured", "Google sign-in is not configured."), HttpContext.TraceIdentifier));

    private IActionResult InvalidGoogleToken() => StatusCode(StatusCodes.Status401Unauthorized,
        new ApiResponse<object>(false, null, new ApiError("google_token_invalid", "Google sign-in could not be verified."), HttpContext.TraceIdentifier));

    private void WriteCookie(AuthSession session)
    {
        var secure = !environment.IsDevelopment() || Request.IsHttps;
        var options = new CookieOptions
        {
            HttpOnly = true,
            Secure = secure,
            SameSite = _sameSite,
            Path = "/api/auth",
            Expires = session.IsPersistent
                ? new DateTimeOffset(DateTime.SpecifyKind(session.RefreshExpiresAtUtc, DateTimeKind.Utc))
                : null,
            IsEssential = true
        };
        // The frontend and API use different sites. CHIPS lets browsers that
        // block unpartitioned third-party cookies keep this cookie for CourseHub.
        if (secure && _sameSite == SameSiteMode.None) options.Extensions.Add("Partitioned");
        Response.Cookies.Append(CookieName, session.RefreshToken, options);
    }
}


