using System.Security.Cryptography;
using System.Text;
using CourseHub.BLL.Abstractions;
using CourseHub.BLL.DTOs.Auth;
using CourseHub.BLL.Abstractions.Repositories;
using CourseHub.BLL.Options;
using CourseHub.BLL.Results;
using CourseHub.Domain.Entities;
using FluentValidation;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CourseHub.BLL.Services;

public sealed class AuthService(
    UserManager<ApplicationUser> users,
    SignInManager<ApplicationUser> signIn,
    IUnitOfWork unitOfWork,
    ITokenService tokens,
    IValidator<RegisterRequest> registerValidator,
    IValidator<LoginRequest> loginValidator,
    IOptions<JwtOptions> jwt,
    TimeProvider timeProvider,
    ILogger<AuthService> logger) : IAuthService
{
    private const string TokenProvider = "CourseHub";
    private const string TokenName = "refreshToken";

    public async Task<Result<UserDto>> RegisterAsync(RegisterRequest request, CancellationToken ct)
    {
        var validation = await registerValidator.ValidateAsync(request, ct);
        if (!validation.IsValid) return Error.Validation(Details(validation.Errors));
        var email = request.Email.Trim().ToLowerInvariant();
        if (await users.FindByEmailAsync(email) is not null)
            return Error.Conflict(ErrorCodes.EmailTaken, "An account with this email already exists.");
        if (await unitOfWork.Users.StudentCodeExistsAsync(request.StudentCode, ct))
            return Error.Conflict(ErrorCodes.StudentCodeTaken, "A student with this code already exists.");
        var specialization = await unitOfWork.Specializations.GetByIdAsync(request.SpecializationId, ct);
        if (specialization is null || !specialization.IsActive)
            return Error.NotFound(ErrorCodes.SpecializationNotFound, "The selected specialization was not found.");

        var user = new ApplicationUser
        {
            UserName = email, Email = email, FullName = request.FullName.Trim(), StudentCode = request.StudentCode,
            EnrollmentYear = request.EnrollmentYear, SpecializationId = specialization.Id,
            IsActive = true, CreatedAt = timeProvider.GetUtcNow().UtcDateTime
        };
        var created = await users.CreateAsync(user, request.Password);
        if (!created.Succeeded) return Error.Validation(IdentityDetails(created));
        var assigned = await users.AddToRoleAsync(user, Domain.Constants.Roles.Student);
        if (!assigned.Succeeded)
        {
            await users.DeleteAsync(user);
            logger.LogError("Could not assign Student role to new user {UserId}", user.Id);
            return Error.Unexpected();
        }
        return ToDto(user, Domain.Constants.Roles.Student, specialization, timeProvider.GetUtcNow());
    }

    public async Task<Result<AuthSession>> LoginAsync(LoginRequest request, string? ip, CancellationToken ct)
    {
        var validation = await loginValidator.ValidateAsync(request, ct);
        if (!validation.IsValid) return Error.Validation(Details(validation.Errors));
        var email = request.Email.Trim();
        var user = await users.FindByEmailAsync(email);
        if (user is null) return Error.Unauthorized(ErrorCodes.InvalidCredentials, "Email or password is incorrect.");
        if (!user.IsActive) return Error.Forbidden(ErrorCodes.AccountDisabled, "This account is disabled.");
        var check = await signIn.CheckPasswordSignInAsync(user, request.Password, lockoutOnFailure: true);
        if (check.IsLockedOut) return new Error(ErrorCodes.LockedOut, "Too many failed attempts. Try again later.", ErrorType.Locked);
        if (!check.Succeeded) return Error.Unauthorized(ErrorCodes.InvalidCredentials, "Email or password is incorrect.");
        var role = (await users.GetRolesAsync(user)).FirstOrDefault() ?? Domain.Constants.Roles.Student;
        var pair = tokens.CreateRefreshToken();
        var refreshExpiry = timeProvider.GetUtcNow().AddDays(jwt.Value.RefreshTokenDays).UtcDateTime;
        await StoreRefreshAsync(user, pair.Hash, refreshExpiry);
        var access = tokens.CreateAccessToken(user, role, out var accessExpiry);
        var profile = await unitOfWork.Users.GetWithSpecializationAsync(user.Id, ct);
        logger.LogInformation("User {UserId} logged in from {Ip}", user.Id, ip);
        var uploadCount = await unitOfWork.Users.CountUploadedResourcesAsync(user.Id, ct);
        return Session(user, role, profile?.Specialization, access, accessExpiry, pair.Raw, refreshExpiry, uploadCount);
    }

    public async Task<Result<AuthSession>> RefreshAsync(string? rawToken, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(rawToken)) return Error.Unauthorized(ErrorCodes.RefreshTokenInvalid, "Refresh token is invalid.");
        var hash = tokens.Hash(rawToken);
        var user = await unitOfWork.Users.FindByRefreshTokenHashAsync(hash, ct);
        if (user is null) return Error.Unauthorized(ErrorCodes.RefreshTokenInvalid, "Refresh token is invalid.");
        var stored = await users.GetAuthenticationTokenAsync(user, TokenProvider, TokenName);
        var parts = stored?.Split('|');
        if (parts is null || parts.Length < 2) return Error.Unauthorized(ErrorCodes.RefreshTokenInvalid, "Refresh token is invalid.");
        if (!FixedTimeEquals(parts[0], hash))
        {
            // A previous token was replayed; invalidate the currently stored token.
            await users.RemoveAuthenticationTokenAsync(user, TokenProvider, TokenName);
            return Error.Unauthorized(ErrorCodes.RefreshTokenInvalid, "Refresh token reuse was detected.");
        }
        if (!long.TryParse(parts[1], out var expiryTicks) || new DateTime(expiryTicks, DateTimeKind.Utc) <= timeProvider.GetUtcNow())
        {
            await users.RemoveAuthenticationTokenAsync(user, TokenProvider, TokenName);
            return Error.Unauthorized(ErrorCodes.RefreshTokenInvalid, "Refresh token is expired.");
        }
        var pair = tokens.CreateRefreshToken();
        var refreshExpiry = timeProvider.GetUtcNow().AddDays(jwt.Value.RefreshTokenDays).UtcDateTime;
        await StoreRefreshAsync(user, pair.Hash, refreshExpiry, parts[0]);
        var role = (await users.GetRolesAsync(user)).FirstOrDefault() ?? Domain.Constants.Roles.Student;
        var access = tokens.CreateAccessToken(user, role, out var accessExpiry);
        var profile = await unitOfWork.Users.GetWithSpecializationAsync(user.Id, ct);
        var uploadCount = await unitOfWork.Users.CountUploadedResourcesAsync(user.Id, ct);
        return Session(user, role, profile?.Specialization, access, accessExpiry, pair.Raw, refreshExpiry, uploadCount);
    }

    public async Task<Result> LogoutAsync(string userId, CancellationToken ct)
    {
        var user = await users.FindByIdAsync(userId);
        if (user is not null) await users.RemoveAuthenticationTokenAsync(user, TokenProvider, TokenName);
        return Result.Success();
    }

    public async Task<Result> ChangePasswordAsync(string userId, ChangePasswordRequest request, CancellationToken ct)
    {
        var user = await users.FindByIdAsync(userId);
        if (user is null) return Error.NotFound(ErrorCodes.NotFound, "The account was not found.");

        var changed = await users.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
        return changed.Succeeded ? Result.Success() : Error.Validation(IdentityDetails(changed));
    }

    public async Task<Result<UserDto>> MeAsync(string userId, CancellationToken ct)
    {
        var user = await unitOfWork.Users.GetWithSpecializationAsync(userId, ct);
        if (user is null) return Error.NotFound(ErrorCodes.NotFound, "The account was not found.");
        var role = (await users.GetRolesAsync(user)).FirstOrDefault() ?? Domain.Constants.Roles.Student;
        var uploadCount = await unitOfWork.Users.CountUploadedResourcesAsync(user.Id, ct);
        return ToDto(user, role, user.Specialization, timeProvider.GetUtcNow(), uploadCount);
    }

    private async Task StoreRefreshAsync(ApplicationUser user, string hash, DateTime expiresAtUtc, string? previousHash = null)
    {
        // Uses ASP.NET Identity's UserTokens table. No custom refresh-token table is created.
        var data = $"{hash}|{expiresAtUtc.Ticks}|{previousHash}|";
        var result = await users.SetAuthenticationTokenAsync(user, TokenProvider, TokenName, data);
        if (!result.Succeeded) throw new InvalidOperationException("Identity could not persist the refresh token.");
    }

    private AuthSession Session(ApplicationUser user, string role, Specialization? specialization, string access, DateTime accessExpiry, string refresh, DateTime refreshExpiry, int uploadCount) =>
        new(new AuthResponse(access, accessExpiry, ToDto(user, role, specialization, timeProvider.GetUtcNow(), uploadCount)), refresh, refreshExpiry);

    private static UserDto ToDto(ApplicationUser user, string role, Specialization? specialization, DateTimeOffset now, int uploadCount = 0)
    {
        int? level = user.EnrollmentYear is null ? null : Math.Clamp((now.Month >= 9 ? now.Year : now.Year - 1) - user.EnrollmentYear.Value + 1, 1, 4);
        var spec = specialization is null ? null : new SpecializationSummary(specialization.Id, specialization.Name, specialization.Code);
        var displayRole = role == Domain.Constants.Roles.CohortAdmin ? Domain.Constants.Roles.Admin : role;
        var scope = role == Domain.Constants.Roles.CohortAdmin ? "Cohort" : role == Domain.Constants.Roles.Admin ? "System" : null;
        return new UserDto(user.Id, user.FullName, user.Email ?? string.Empty, displayRole, user.StudentCode, user.EnrollmentYear, level, spec, scope, uploadCount);
    }

    private static IReadOnlyDictionary<string, string[]> Details(IEnumerable<FluentValidation.Results.ValidationFailure> failures) =>
        failures.GroupBy(x => char.ToLowerInvariant(x.PropertyName[0]) + x.PropertyName[1..]).ToDictionary(g => g.Key, g => g.Select(x => x.ErrorMessage).Distinct().ToArray());

    private static IReadOnlyDictionary<string, string[]> IdentityDetails(IdentityResult result) =>
        result.Errors.GroupBy(e => e.Code).ToDictionary(g => g.Key, g => g.Select(e => e.Description).ToArray());

    private static bool FixedTimeEquals(string expected, string actual)
    {
        var a = Encoding.UTF8.GetBytes(expected); var b = Encoding.UTF8.GetBytes(actual);
        return a.Length == b.Length && CryptographicOperations.FixedTimeEquals(a, b);
    }
}


