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
using CourseHub.BLL.Validators;

namespace CourseHub.BLL.Services;

public sealed class AuthService(
    UserManager<ApplicationUser> users,
    SignInManager<ApplicationUser> signIn,
    IEmailSender emailSender,
    IUnitOfWork unitOfWork,
    ITokenService tokens,
    RefreshTokenProtector refreshTokenProtector,
    IValidator<RegisterRequest> registerValidator,
    IValidator<LoginRequest> loginValidator,
    IOptions<JwtOptions> jwt,
    TimeProvider timeProvider,
    ILogger<AuthService> logger) : IAuthService
{
    private const string TokenProvider = "CourseHub";
    private const string RegistrationOtpTokenName = "registrationOtp";
    private const string PasswordResetOtpTokenName = "passwordResetOtp";
    private const int RegistrationOtpLifetimeSeconds = 600;
    private const int RegistrationOtpMaxAttempts = 5;
    private const int PasswordResetOtpLifetimeSeconds = 600;
    private const int PasswordResetOtpMaxAttempts = 5;
    private static readonly TimeSpan ConcurrentRefreshGracePeriod = TimeSpan.FromSeconds(60);

    public async Task<Result<RegistrationEmailCodeResponse>> RegisterAsync(RegisterRequest request, string? ip, CancellationToken ct)
    {
        var normalizedIp = NormalizeIp(ip);
        if (normalizedIp is not null && await unitOfWork.Users.IsIpBannedAsync(normalizedIp, ct))
            return Error.Forbidden("ip_banned", "Registration is unavailable from this network.");
        var validation = await registerValidator.ValidateAsync(request, ct);
        if (!validation.IsValid) return Error.Validation(Details(validation.Errors));
        var email = request.Email.Trim().ToLowerInvariant();
        await unitOfWork.PendingRegistrations.RemoveExpiredAsync(timeProvider.GetUtcNow().UtcDateTime, ct);
        if (await unitOfWork.Users.IsEmailBlacklistedAsync(email.ToUpperInvariant(), ct))
            return Error.Forbidden("email_blacklisted", "This email is blocked from registering.");
        var existingUser = await users.FindByEmailAsync(email);
        if (existingUser is not null)
        {
            if (existingUser.EmailConfirmed)
                return Error.Conflict(ErrorCodes.EmailTaken, "An account with this email already exists.");
            // Older builds created an Identity user before OTP verification. Remove that
            // abandoned shell and restart through the pending-registration flow below.
            var removed = await users.DeleteAsync(existingUser);
            if (!removed.Succeeded) return Error.Unexpected();
        }
        if (await unitOfWork.Users.StudentCodeExistsAsync(request.StudentCode, ct))
            return Error.Conflict(ErrorCodes.StudentCodeTaken, "A student with this code already exists.");
        var pendingForCode = await unitOfWork.PendingRegistrations.StudentCodeExistsAsync(request.StudentCode, email, ct);
        if (pendingForCode)
            return Error.Conflict(ErrorCodes.StudentCodeTaken, "A registration with this student code is already awaiting email verification.");
        Specialization? specialization = null;
        if (request.SpecializationId is not null)
        {
            specialization = await unitOfWork.Specializations.GetByIdAsync(request.SpecializationId.Value, ct);
            var level = GetCurrentLevel(request.EnrollmentYear);
            var isGeneral = string.Equals(specialization?.Code, "GEN", StringComparison.OrdinalIgnoreCase);
            if (specialization is null || !specialization.IsActive || (level >= 4 && isGeneral) || (level <= 2 && !isGeneral))
                return Error.NotFound(ErrorCodes.SpecializationNotFound, "Choose an active specialization available for your academic year.");
        }
        if (specialization is null)
            return Error.Validation(new Dictionary<string, string[]> { ["specializationId"] = ["Choose the specialization available for your academic year."] });

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var pending = await unitOfWork.PendingRegistrations.FindByEmailAsync(email, ct);
        if (pending is null)
        {
            pending = new PendingRegistration { Email = email, CreatedAtUtc = now };
            await unitOfWork.PendingRegistrations.AddAsync(pending, ct);
        }
        pending.FullName = request.FullName.Trim();
        pending.StudentCode = request.StudentCode.Trim();
        pending.EnrollmentYear = request.EnrollmentYear;
        pending.SpecializationId = specialization?.Id;
        pending.LastKnownIpAddress = normalizedIp;
        return await IssueRegistrationCodeAsync(pending, ct);
    }

    public async Task<Result<RegistrationEmailCodeResponse>> ResendRegistrationEmailCodeAsync(RegistrationEmailRequest request, string? ip, CancellationToken ct)
    {
        var normalizedIp = NormalizeIp(ip);
        if (normalizedIp is not null && await unitOfWork.Users.IsIpBannedAsync(normalizedIp, ct))
            return Error.Forbidden("ip_banned", "Registration is unavailable from this network.");
        var email = request.Email.Trim().ToLowerInvariant();
        if (!GmailAddress.IsValid(email))
            return Error.Validation(new Dictionary<string, string[]> { ["email"] = ["Enter a valid Gmail address, such as name@gmail.com."] });
        await unitOfWork.PendingRegistrations.RemoveExpiredAsync(timeProvider.GetUtcNow().UtcDateTime, ct);
        var pending = await unitOfWork.PendingRegistrations.FindByEmailAsync(email, ct);
        if (pending is null)
        {
            // Migrate incomplete accounts created by earlier versions into the pending table.
            var legacyUser = await users.FindByEmailAsync(email);
            if (legacyUser is null || legacyUser.EmailConfirmed)
                return new RegistrationEmailCodeResponse(email, RegistrationOtpLifetimeSeconds);
            pending = new PendingRegistration
            {
                Email = email,
                FullName = legacyUser.FullName,
                StudentCode = legacyUser.StudentCode ?? string.Empty,
                EnrollmentYear = legacyUser.EnrollmentYear ?? (short)0,
                SpecializationId = legacyUser.SpecializationId,
                CreatedAtUtc = timeProvider.GetUtcNow().UtcDateTime,
                LastKnownIpAddress = normalizedIp
            };
            await unitOfWork.PendingRegistrations.AddAsync(pending, ct);
            var removed = await users.DeleteAsync(legacyUser);
            if (!removed.Succeeded) return Error.Unexpected();
            await unitOfWork.SaveChangesAsync(ct);
        }
        return await IssueRegistrationCodeAsync(pending, ct);
    }

    public async Task<Result<AuthSession>> VerifyRegistrationEmailAsync(RegistrationEmailCodeRequest request, string? ip, CancellationToken ct)
    {
        if (!System.Text.RegularExpressions.Regex.IsMatch(request.Password ?? string.Empty, "\\A[A-Za-z]", System.Text.RegularExpressions.RegexOptions.CultureInvariant))
            return Error.Validation(new Dictionary<string, string[]> { ["password"] = ["The password must start with an English letter."] });
        var code = (request.Code ?? string.Empty).Trim();
        if (code.Length != 6 || code.Any(character => !char.IsAsciiDigit(character)))
            return Error.Validation(new Dictionary<string, string[]> { ["code"] = ["Enter the 6-digit verification code."] });
        var email = request.Email.Trim().ToLowerInvariant();
        if (!GmailAddress.IsValid(email))
            return Error.Validation(new Dictionary<string, string[]> { ["email"] = ["Enter a valid Gmail address, such as name@gmail.com."] });
        if (string.IsNullOrWhiteSpace(request.Password))
            return Error.Validation(new Dictionary<string, string[]> { ["password"] = ["Enter a password for your account."] });
        await unitOfWork.PendingRegistrations.RemoveExpiredAsync(timeProvider.GetUtcNow().UtcDateTime, ct);
        var pending = await unitOfWork.PendingRegistrations.FindByEmailAsync(email, ct);
        if (pending is null)
            return Error.Unauthorized("registration_otp_invalid", "The verification code is invalid or expired.");
        var normalizedIp = NormalizeIp(ip);
        if (normalizedIp is not null && await unitOfWork.Users.IsIpBannedAsync(normalizedIp, ct))
            return Error.Forbidden("account_banned", "This account is disabled.");
        if (pending.VerificationAttempts >= RegistrationOtpMaxAttempts)
            return new Error("registration_otp_locked", "Too many incorrect codes. Request a new code.", ErrorType.Locked);
        if (pending.VerificationCodeExpiresAtUtc <= timeProvider.GetUtcNow().UtcDateTime)
            return Error.Unauthorized("registration_otp_expired", "The verification code expired. Request a new code.");

        var expectedHash = HashRegistrationCode(email, code);
        if (!FixedTimeEquals(pending.VerificationCodeHash, expectedHash))
        {
            pending.VerificationAttempts += 1;
            await unitOfWork.SaveChangesAsync(ct);
            return Error.Unauthorized("registration_otp_invalid", "The verification code is incorrect.");
        }

        if (await users.FindByEmailAsync(email) is not null)
            return Error.Conflict(ErrorCodes.EmailTaken, "An account with this email already exists.");
        if (await unitOfWork.Users.StudentCodeExistsAsync(pending.StudentCode, ct))
            return Error.Conflict(ErrorCodes.StudentCodeTaken, "A student with this code already exists.");

        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            FullName = pending.FullName,
            StudentCode = pending.StudentCode,
            EnrollmentYear = pending.EnrollmentYear,
            SpecializationId = pending.SpecializationId,
            IsActive = true,
            CreatedAt = timeProvider.GetUtcNow().UtcDateTime,
            LastKnownIpAddress = normalizedIp ?? pending.LastKnownIpAddress
        };
        await using var transaction = await unitOfWork.BeginTransactionAsync(ct);
        var created = await users.CreateAsync(user);
        if (!created.Succeeded) return Error.Validation(IdentityDetails(created));
        var passwordResult = await users.AddPasswordAsync(user, request.Password);
        if (!passwordResult.Succeeded) return Error.Validation(IdentityDetails(passwordResult));
        var assigned = await users.AddToRoleAsync(user, Domain.Constants.Roles.Student);
        if (!assigned.Succeeded) return Error.Unexpected();
        unitOfWork.PendingRegistrations.Remove(pending);
        await unitOfWork.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        logger.LogInformation("Email verified for user {UserId}", user.Id);
        return await CreateSessionAsync(user, ct);
    }

    private async Task<Result<RegistrationEmailCodeResponse>> IssueRegistrationCodeAsync(PendingRegistration pending, CancellationToken ct)
    {
        var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
        pending.VerificationCodeHash = HashRegistrationCode(pending.Email, code);
        pending.VerificationCodeExpiresAtUtc = timeProvider.GetUtcNow().AddSeconds(RegistrationOtpLifetimeSeconds).UtcDateTime;
        pending.VerificationAttempts = 0;
        await unitOfWork.SaveChangesAsync(ct);

        try
        {
            await emailSender.SendRegistrationCodeAsync(pending.Email, pending.FullName, code, ct);
            return new RegistrationEmailCodeResponse(pending.Email, RegistrationOtpLifetimeSeconds);
        }
        catch (Exception ex)
        {
            logger.LogError("Registration verification email could not be sent ({ExceptionType})", ex.GetType().Name);
            return Error.ServiceUnavailable("email_delivery_unavailable", "Email verification is temporarily unavailable. Try again later.");
        }
    }

    private string HashRegistrationCode(string email, string code)
    {
        var key = Encoding.UTF8.GetBytes(jwt.Value.Key);
        var payload = Encoding.UTF8.GetBytes($"{email}:{code}");
        return Convert.ToHexString(HMACSHA256.HashData(key, payload));
    }

    private string HashPasswordResetCode(string email, string userId, string code)
    {
        var key = Encoding.UTF8.GetBytes(jwt.Value.Key);
        var payload = Encoding.UTF8.GetBytes($"reset:{email}:{userId}:{code}");
        return Convert.ToHexString(HMACSHA256.HashData(key, payload));
    }

    public async Task<Result<PasswordResetCodeResponse>> ForgotPasswordAsync(ForgotPasswordRequest request, string? ip, CancellationToken ct)
    {
        var normalizedIp = NormalizeIp(ip);
        if (normalizedIp is not null && await unitOfWork.Users.IsIpBannedAsync(normalizedIp, ct))
            return Error.Forbidden("ip_banned", "Password reset is unavailable from this network.");
        var email = (request.Email ?? string.Empty).Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(email) || email.Length > 254 || !System.Net.Mail.MailAddress.TryCreate(email, out _))
            return Error.Validation(new Dictionary<string, string[]> { ["email"] = ["Enter a valid email address."] });

        var user = await users.FindByEmailAsync(email);
        // Avoid revealing whether an account exists for this email.
        if (user is null || !user.IsActive || user.IsBanned || !user.EmailConfirmed)
            return new PasswordResetCodeResponse(email, PasswordResetOtpLifetimeSeconds);

        var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
        var expiresAt = timeProvider.GetUtcNow().AddSeconds(PasswordResetOtpLifetimeSeconds).UtcDateTime;
        var tokenValue = $"{HashPasswordResetCode(email, user.Id, code)}|{expiresAt.Ticks}|0";
        var saved = await users.SetAuthenticationTokenAsync(user, TokenProvider, PasswordResetOtpTokenName, tokenValue);
        if (!saved.Succeeded) return Error.Unexpected();

        try
        {
            await emailSender.SendPasswordResetCodeAsync(user.Email!, user.FullName, code, ct);
            return new PasswordResetCodeResponse(email, PasswordResetOtpLifetimeSeconds);
        }
        catch (Exception ex)
        {
            await users.RemoveAuthenticationTokenAsync(user, TokenProvider, PasswordResetOtpTokenName);
            logger.LogError("Password reset email could not be sent ({ExceptionType})", ex.GetType().Name);
            return Error.ServiceUnavailable("email_delivery_unavailable", "Email delivery is temporarily unavailable. Try again later.");
        }
    }

    public async Task<Result> ResetPasswordAsync(ResetPasswordRequest request, string? ip, CancellationToken ct)
    {
        var normalizedIp = NormalizeIp(ip);
        if (normalizedIp is not null && await unitOfWork.Users.IsIpBannedAsync(normalizedIp, ct))
            return Error.Forbidden("ip_banned", "Password reset is unavailable from this network.");
        var email = (request.Email ?? string.Empty).Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(email) || email.Length > 254 || !System.Net.Mail.MailAddress.TryCreate(email, out _))
            return Error.Validation(new Dictionary<string, string[]> { ["email"] = ["Enter a valid email address."] });
        var code = (request.Code ?? string.Empty).Trim();
        if (code.Length != 6 || code.Any(character => !char.IsAsciiDigit(character)))
            return Error.Validation(new Dictionary<string, string[]> { ["code"] = ["Enter the 6-digit verification code."] });
        if (string.IsNullOrWhiteSpace(request.NewPassword))
            return Error.Validation(new Dictionary<string, string[]> { ["newPassword"] = ["Enter a new password."] });
        if (!System.Text.RegularExpressions.Regex.IsMatch(request.NewPassword, "\\A[A-Za-z]", System.Text.RegularExpressions.RegexOptions.CultureInvariant))
            return Error.Validation(new Dictionary<string, string[]> { ["newPassword"] = ["The password must start with an English letter."] });

        var user = await users.FindByEmailAsync(email);
        if (user is null)
            return Error.Unauthorized("password_reset_otp_invalid", "The reset code is invalid or expired.");
        if (!user.IsActive || user.IsBanned)
            return Error.Forbidden(user.IsBanned ? "account_banned" : ErrorCodes.AccountDisabled, "This account is disabled.");

        var stored = await users.GetAuthenticationTokenAsync(user, TokenProvider, PasswordResetOtpTokenName);
        if (string.IsNullOrWhiteSpace(stored))
            return Error.Unauthorized("password_reset_otp_invalid", "The reset code is invalid or expired.");
        var parts = stored.Split('|');
        if (parts.Length != 3 || !long.TryParse(parts[1], out var expiresTicks) || !int.TryParse(parts[2], out var attempts))
            return Error.Unauthorized("password_reset_otp_invalid", "The reset code is invalid or expired.");
        if (attempts >= PasswordResetOtpMaxAttempts)
            return new Error("password_reset_otp_locked", "Too many incorrect codes. Request a new code.", ErrorType.Locked);
        if (new DateTime(expiresTicks, DateTimeKind.Utc) <= timeProvider.GetUtcNow().UtcDateTime)
        {
            await users.RemoveAuthenticationTokenAsync(user, TokenProvider, PasswordResetOtpTokenName);
            return Error.Unauthorized("password_reset_otp_expired", "The reset code expired. Request a new code.");
        }

        var expectedHash = HashPasswordResetCode(email, user.Id, code);
        if (!FixedTimeEquals(parts[0], expectedHash))
        {
            var updated = $"{parts[0]}|{expiresTicks}|{attempts + 1}";
            var saved = await users.SetAuthenticationTokenAsync(user, TokenProvider, PasswordResetOtpTokenName, updated);
            if (!saved.Succeeded) return Error.Unexpected();
            return Error.Unauthorized("password_reset_otp_invalid", "The reset code is incorrect.");
        }

        IdentityResult changed;
        if (await users.HasPasswordAsync(user))
        {
            var resetToken = await users.GeneratePasswordResetTokenAsync(user);
            changed = await users.ResetPasswordAsync(user, resetToken, request.NewPassword);
        }
        else
        {
            changed = await users.AddPasswordAsync(user, request.NewPassword);
        }
        if (!changed.Succeeded) return Error.Validation(IdentityDetails(changed));

        await users.RemoveAuthenticationTokenAsync(user, TokenProvider, PasswordResetOtpTokenName);
        await users.SetLockoutEndDateAsync(user, null);
        await users.ResetAccessFailedCountAsync(user);
        await unitOfWork.Users.RemoveAllRefreshTokensAsync(user.Id, ct);
        await users.UpdateSecurityStampAsync(user);
        logger.LogInformation("Password reset completed for user {UserId}", user.Id);
        return Result.Success();
    }

    private static string? NormalizeIp(string? ip)
    {
        if (!System.Net.IPAddress.TryParse(ip, out var address)) return null;
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        return address.ToString();
    }

    private int GetCurrentLevel(short enrollmentYear) =>
        CourseHub.Domain.Helpers.AcademicLevelHelper.GetLevel(enrollmentYear, timeProvider.GetUtcNow());

    public async Task<Result<AuthSession>> LoginAsync(LoginRequest request, string? ip, CancellationToken ct)
    {
        var normalizedIp = NormalizeIp(ip);
        if (normalizedIp is not null && await unitOfWork.Users.IsIpBannedAsync(normalizedIp, ct))
            return Error.Forbidden("ip_banned", "Sign in is unavailable from this network.");
        var validation = await loginValidator.ValidateAsync(request, ct);
        if (!validation.IsValid) return Error.Validation(Details(validation.Errors));
        var email = request.Email.Trim();
        var user = await users.FindByEmailAsync(email);
        if (user is null)
        {
            // OTP-first registrations are stored as pending records until verified.
            // Give the client a specific recovery path without revealing whether
            // unrelated email addresses exist in the user table.
            if (await unitOfWork.PendingRegistrations.FindByEmailAsync(email.ToLowerInvariant(), ct) is not null)
                return Error.Forbidden("email_not_verified", "Verify your email to finish creating your account.");
            return Error.Unauthorized(ErrorCodes.InvalidCredentials, "Email or password is incorrect.");
        }
        if (!user.IsActive || user.IsBanned) return Error.Forbidden(user.IsBanned ? "account_banned" : ErrorCodes.AccountDisabled, "This account is disabled.");
        var check = await signIn.CheckPasswordSignInAsync(user, request.Password, lockoutOnFailure: true);
        if (check.IsLockedOut) return new Error(ErrorCodes.LockedOut, "Too many failed attempts. Try again later.", ErrorType.Locked);
        if (!check.Succeeded) return Error.Unauthorized(ErrorCodes.InvalidCredentials, "Email or password is incorrect.");
        if (!GmailAddress.IsValid(user.Email) &&
            (await users.IsInRoleAsync(user, Domain.Constants.Roles.Student) || await users.IsInRoleAsync(user, Domain.Constants.Roles.Graduated) || await users.IsInRoleAsync(user, Domain.Constants.Roles.CohortAdmin)))
            return Error.Forbidden("gmail_required", "Student and cohort administrator accounts must use a @gmail.com address.");
        if (!user.EmailConfirmed && (await users.IsInRoleAsync(user, Domain.Constants.Roles.Student) || await users.IsInRoleAsync(user, Domain.Constants.Roles.Graduated)))
            return Error.Forbidden("email_not_verified", "Verify your email before signing in.");
        if (normalizedIp is not null)
        {
            user.LastKnownIpAddress = normalizedIp;
            if (!(await users.UpdateAsync(user)).Succeeded) return Error.Unexpected();
        }
        logger.LogInformation("User {UserId} logged in from {Ip}", user.Id, ip);
        return await CreateSessionAsync(user, ct, request.RememberMe);
    }

    public async Task<Result<GoogleSignInOutcome>> GoogleLoginAsync(GoogleIdentity identity, string? ip, CancellationToken ct, bool rememberMe = false)
    {
        var normalizedIp = NormalizeIp(ip);
        if (normalizedIp is not null && await unitOfWork.Users.IsIpBannedAsync(normalizedIp, ct))
            return Error.Forbidden("ip_banned", "Sign in is unavailable from this network.");
        var user = await users.FindByLoginAsync("Google", identity.Subject);
        if (user is null)
        {
            user = await users.FindByEmailAsync(identity.Email);
            if (user is not null)
            {
                if (!user.IsActive || user.IsBanned) return Error.Forbidden("account_banned", "This account is disabled.");
                var linked = await users.AddLoginAsync(user, new UserLoginInfo("Google", identity.Subject, "Google"));
                if (!linked.Succeeded)
                    return Error.Conflict(ErrorCodes.EmailTaken, "This Google account could not be linked to the existing account.");
                if (!user.EmailConfirmed)
                {
                    if (await users.HasPasswordAsync(user))
                    {
                        var removedPassword = await users.RemovePasswordAsync(user);
                        if (!removedPassword.Succeeded) return Error.Unexpected();
                    }
                    user.EmailConfirmed = true;
                    var confirmed = await users.UpdateAsync(user);
                    if (!confirmed.Succeeded) return Error.Unexpected();
                    await users.RemoveAuthenticationTokenAsync(user, TokenProvider, RegistrationOtpTokenName);
                }
            }
        }

        if (user is null && !GmailAddress.IsValid(identity.Email))
            return Error.Validation(new Dictionary<string, string[]> { ["email"] = ["Google registration requires a @gmail.com address."] });
        if (user is null && await unitOfWork.Users.IsEmailBlacklistedAsync(identity.Email.Trim().ToUpperInvariant(), ct))
            return Error.Forbidden("email_blacklisted", "This email is blocked from registering.");
        if (user is null)
            return GoogleSignInOutcomeResult(new GoogleSignInOutcome(true, identity.Email, identity.FullName, null));
        if (!user.IsActive || user.IsBanned) return Error.Forbidden(user.IsBanned ? "account_banned" : ErrorCodes.AccountDisabled, "This account is disabled.");
        if (!GmailAddress.IsValid(user.Email) &&
            (await users.IsInRoleAsync(user, Domain.Constants.Roles.Student) || await users.IsInRoleAsync(user, Domain.Constants.Roles.Graduated) || await users.IsInRoleAsync(user, Domain.Constants.Roles.CohortAdmin)))
            return Error.Forbidden("gmail_required", "Student and cohort administrator accounts must use a @gmail.com address.");

        if (normalizedIp is not null)
        {
            user.LastKnownIpAddress = normalizedIp;
            if (!(await users.UpdateAsync(user)).Succeeded) return Error.Unexpected();
        }
        logger.LogInformation("User {UserId} signed in with Google from {Ip}", user.Id, normalizedIp);
        var session = await CreateSessionAsync(user, ct, rememberMe);
        return GoogleSignInOutcomeResult(new GoogleSignInOutcome(false, null, null, session));
    }

    public async Task<Result<AuthSession>> CompleteGoogleRegistrationAsync(GoogleIdentity identity, GoogleStudentProfileRequest request, string? ip, CancellationToken ct, bool rememberMe = false)
    {
        var normalizedIp = NormalizeIp(ip);
        if (normalizedIp is not null && await unitOfWork.Users.IsIpBannedAsync(normalizedIp, ct))
            return Error.Forbidden("ip_banned", "Registration is unavailable from this network.");
        var validation = await registerValidator.ValidateAsync(new RegisterRequest(
            identity.FullName, identity.Email, "GoogleLoginA1", request.StudentCode,
            request.EnrollmentYear, request.SpecializationId), ct);
        if (!validation.IsValid) return Error.Validation(Details(validation.Errors));

        var existingLogin = await users.FindByLoginAsync("Google", identity.Subject);
        if (existingLogin is not null)
        {
            if (!existingLogin.IsActive || existingLogin.IsBanned) return Error.Forbidden(existingLogin.IsBanned ? "account_banned" : ErrorCodes.AccountDisabled, "This account is disabled.");
            return await CreateSessionAsync(existingLogin, ct, rememberMe);
        }
        if (await unitOfWork.Users.IsEmailBlacklistedAsync(identity.Email.Trim().ToUpperInvariant(), ct))
            return Error.Forbidden("email_blacklisted", "This email is blocked from registering.");
        if (await users.FindByEmailAsync(identity.Email) is not null)
            return Error.Conflict(ErrorCodes.EmailTaken, "An account with this email already exists. Sign in with Google to connect it.");
        if (await unitOfWork.Users.StudentCodeExistsAsync(request.StudentCode, ct))
            return Error.Conflict(ErrorCodes.StudentCodeTaken, "A student with this code already exists.");
        Specialization? specialization = null;
        if (request.SpecializationId is not null)
        {
            specialization = await unitOfWork.Specializations.GetByIdAsync(request.SpecializationId.Value, ct);
            var level = GetCurrentLevel(request.EnrollmentYear);
            var isGeneral = string.Equals(specialization?.Code, "GEN", StringComparison.OrdinalIgnoreCase);
            if (specialization is null || !specialization.IsActive || (level >= 4 && isGeneral) || (level <= 2 && !isGeneral))
                return Error.NotFound(ErrorCodes.SpecializationNotFound, "Choose an active specialization available for your academic year.");
        }
        if (specialization is null)
            return Error.Validation(new Dictionary<string, string[]> { ["specializationId"] = ["Choose the specialization available for your academic year."] });

        var user = new ApplicationUser
        {
            UserName = identity.Email,
            Email = identity.Email,
            EmailConfirmed = true,
            FullName = identity.FullName.Trim(),
            StudentCode = request.StudentCode.Trim(),
            EnrollmentYear = request.EnrollmentYear,
            SpecializationId = specialization?.Id,
            IsActive = true,
            CreatedAt = timeProvider.GetUtcNow().UtcDateTime,
            LastKnownIpAddress = normalizedIp
        };
        var created = await users.CreateAsync(user);
        if (!created.Succeeded) return Error.Validation(IdentityDetails(created));

        var linked = await users.AddLoginAsync(user, new UserLoginInfo("Google", identity.Subject, "Google"));
        if (!linked.Succeeded)
        {
            await users.DeleteAsync(user);
            return Error.Conflict(ErrorCodes.EmailTaken, "This Google account could not be linked.");
        }

        var assigned = await users.AddToRoleAsync(user, Domain.Constants.Roles.Student);
        if (!assigned.Succeeded)
        {
            await users.DeleteAsync(user);
            logger.LogError("Could not assign Student role to Google user {UserId}", user.Id);
            return Error.Unexpected();
        }

        logger.LogInformation("User {UserId} registered with Google from {Ip}", user.Id, normalizedIp);
        return await CreateSessionAsync(user, ct, rememberMe);
    }

    public async Task<Result<AuthSession>> RefreshAsync(string? rawToken, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(rawToken)) return Error.Unauthorized(ErrorCodes.RefreshTokenInvalid, "Refresh token is invalid.");
        var hash = tokens.Hash(rawToken);
        var storedToken = await unitOfWork.Users.FindRefreshTokenByHashAsync(hash, ct);
        if (storedToken is null) return Error.Unauthorized(ErrorCodes.RefreshTokenInvalid, "Refresh token is invalid.");
        var user = storedToken.User;
        if (!user.IsActive || user.IsBanned)
        {
            await unitOfWork.Users.RemoveRefreshTokenAsync(storedToken.Id, ct);
            return Error.Unauthorized(ErrorCodes.AccountDisabled, "This account is disabled.");
        }
        if (!FixedTimeEquals(storedToken.TokenHash, hash))
        {
            if (TryRecoverConcurrentRefresh(storedToken, hash, out var currentRawToken))
                return await CreateRefreshedSessionAsync(user, currentRawToken, new DateTime(storedToken.ExpiresAtTicks, DateTimeKind.Utc), storedToken.IsPersistent, ct);

            // A previous token was replayed; invalidate the currently stored token.
            await unitOfWork.Users.RemoveRefreshTokenAsync(storedToken.Id, ct);
            return Error.Unauthorized(ErrorCodes.RefreshTokenInvalid, "Refresh token reuse was detected.");
        }
        if (new DateTime(storedToken.ExpiresAtTicks, DateTimeKind.Utc) <= timeProvider.GetUtcNow())
        {
            await unitOfWork.Users.RemoveRefreshTokenAsync(storedToken.Id, ct);
            return Error.Unauthorized(ErrorCodes.RefreshTokenInvalid, "Refresh token is expired.");
        }
        var pair = tokens.CreateRefreshToken();
        var now = timeProvider.GetUtcNow();
        var isPersistent = storedToken.IsPersistent;
        var refreshDays = isPersistent ? jwt.Value.RememberMeRefreshTokenDays : jwt.Value.RefreshTokenDays;
        var refreshExpiry = now.AddDays(refreshDays).UtcDateTime;
        var replacement = new RefreshToken
        {
            Id = storedToken.Id,
            UserId = user.Id,
            TokenHash = pair.Hash,
            PreviousTokenHash = storedToken.TokenHash,
            PreviousTokenGraceExpiresAtTicks = now.Add(ConcurrentRefreshGracePeriod).UtcDateTime.Ticks,
            ExpiresAtTicks = refreshExpiry.Ticks,
            IsPersistent = isPersistent,
            ProtectedCurrentToken = refreshTokenProtector.Protect(pair.Raw)
        };
        if (!await unitOfWork.Users.TryRotateRefreshTokenAsync(storedToken.Id, storedToken.TokenHash, replacement, ct))
        {
            var concurrentToken = await unitOfWork.Users.FindRefreshTokenByHashAsync(hash, ct);
            if (concurrentToken is not null && TryRecoverConcurrentRefresh(concurrentToken, hash, out var concurrentRawToken))
                return await CreateRefreshedSessionAsync(user, concurrentRawToken,
                    new DateTime(concurrentToken.ExpiresAtTicks, DateTimeKind.Utc), concurrentToken.IsPersistent, ct);
            return Error.Unauthorized(ErrorCodes.RefreshTokenInvalid, "Refresh token is invalid.");
        }
        return await CreateRefreshedSessionAsync(user, pair.Raw, refreshExpiry, isPersistent, ct);
    }

    public async Task<Result> LogoutAsync(string userId, string? rawRefreshToken, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(rawRefreshToken))
        {
            var session = await unitOfWork.Users.FindRefreshTokenByHashAsync(tokens.Hash(rawRefreshToken), ct);
            if (session is not null && session.UserId == userId)
                await unitOfWork.Users.RemoveRefreshTokenAsync(session.Id, ct);
        }
        return Result.Success();
    }

    public async Task<Result> ChangePasswordAsync(string userId, ChangePasswordRequest request, CancellationToken ct)
    {
        var user = await users.FindByIdAsync(userId);
        if (user is null) return Error.NotFound(ErrorCodes.NotFound, "The account was not found.");

        var changed = await users.HasPasswordAsync(user)
            ? await users.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword)
            : await users.AddPasswordAsync(user, request.NewPassword);
        if (!changed.Succeeded) return Error.Validation(IdentityDetails(changed));
        await unitOfWork.Users.RemoveAllRefreshTokensAsync(userId, ct);
        await users.UpdateSecurityStampAsync(user);
        return Result.Success();
    }

    public async Task<Result<UserDto>> MeAsync(string userId, CancellationToken ct)
    {
        var user = await unitOfWork.Users.GetWithSpecializationAsync(userId, ct);
        if (user is null) return Error.NotFound(ErrorCodes.NotFound, "The account was not found.");
        var role = (await users.GetRolesAsync(user)).FirstOrDefault() ?? Domain.Constants.Roles.Student;
        var uploadCount = await unitOfWork.Users.CountUploadedResourcesAsync(user.Id, ct);
        var isGoogleAccount = await IsGoogleAccountAsync(user);
        return ToDto(user, role, user.Specialization, timeProvider.GetUtcNow(), uploadCount, isGoogleAccount);
    }

    private bool TryRecoverConcurrentRefresh(RefreshToken storedToken, string hash, out string currentRawToken)
    {
        currentRawToken = string.Empty;
        if (storedToken.PreviousTokenGraceExpiresAtTicks is not long graceExpiryTicks
            || graceExpiryTicks <= timeProvider.GetUtcNow().UtcDateTime.Ticks
            || storedToken.ExpiresAtTicks <= timeProvider.GetUtcNow().UtcDateTime.Ticks
            || !FixedTimeEquals(storedToken.PreviousTokenHash ?? string.Empty, hash)
            || string.IsNullOrWhiteSpace(storedToken.ProtectedCurrentToken)) return false;
        return refreshTokenProtector.TryUnprotect(storedToken.ProtectedCurrentToken, out currentRawToken);
    }

    private async Task<AuthSession> CreateRefreshedSessionAsync(ApplicationUser user, string refreshToken, DateTime refreshExpiry, bool isPersistent, CancellationToken ct)
    {
        var role = (await users.GetRolesAsync(user)).FirstOrDefault() ?? Domain.Constants.Roles.Student;
        var access = tokens.CreateAccessToken(user, role, out var accessExpiry,
            isPersistent ? TimeSpan.FromDays(jwt.Value.RememberMeAccessTokenDays) : null);
        var profile = await unitOfWork.Users.GetWithSpecializationAsync(user.Id, ct);
        var uploadCount = await unitOfWork.Users.CountUploadedResourcesAsync(user.Id, ct);
        return await SessionAsync(user, role, profile?.Specialization, access, accessExpiry, refreshToken, refreshExpiry, isPersistent, uploadCount);
    }

    private Task StoreRefreshAsync(ApplicationUser user, string rawToken, string hash, DateTime expiresAtUtc, bool isPersistent, CancellationToken ct)
    {
        return unitOfWork.Users.StoreRefreshTokenAsync(new RefreshToken
        {
            UserId = user.Id,
            TokenHash = hash,
            ExpiresAtTicks = expiresAtUtc.Ticks,
            IsPersistent = isPersistent,
            ProtectedCurrentToken = refreshTokenProtector.Protect(rawToken)
        }, ct);
    }

    private async Task<AuthSession> SessionAsync(ApplicationUser user, string role, Specialization? specialization, string access, DateTime accessExpiry, string refresh, DateTime refreshExpiry, bool isPersistent, int uploadCount)
    {
        var isGoogleAccount = await IsGoogleAccountAsync(user);
        return new(new AuthResponse(access, accessExpiry, ToDto(user, role, specialization, timeProvider.GetUtcNow(), uploadCount, isGoogleAccount)), refresh, refreshExpiry, isPersistent);
    }

    private async Task<bool> IsGoogleAccountAsync(ApplicationUser user) =>
        (await users.GetLoginsAsync(user)).Any(login => string.Equals(login.LoginProvider, "Google", StringComparison.OrdinalIgnoreCase));

    private async Task<AuthSession> CreateSessionAsync(ApplicationUser user, CancellationToken ct, bool isPersistent = false)
    {
        user.LastLoginAtUtc = timeProvider.GetUtcNow().UtcDateTime;
        if (!(await users.UpdateAsync(user)).Succeeded) throw new InvalidOperationException("Could not update user login timestamp.");
        var role = (await users.GetRolesAsync(user)).FirstOrDefault() ?? Domain.Constants.Roles.Student;
        var pair = tokens.CreateRefreshToken();
        var refreshDays = isPersistent ? jwt.Value.RememberMeRefreshTokenDays : jwt.Value.RefreshTokenDays;
        var refreshExpiry = timeProvider.GetUtcNow().AddDays(refreshDays).UtcDateTime;
        await StoreRefreshAsync(user, pair.Raw, pair.Hash, refreshExpiry, isPersistent, ct);
        var access = tokens.CreateAccessToken(user, role, out var accessExpiry,
            isPersistent ? TimeSpan.FromDays(jwt.Value.RememberMeAccessTokenDays) : null);
        var profile = await unitOfWork.Users.GetWithSpecializationAsync(user.Id, ct);
        var uploadCount = await unitOfWork.Users.CountUploadedResourcesAsync(user.Id, ct);
        return await SessionAsync(user, role, profile?.Specialization, access, accessExpiry, pair.Raw, refreshExpiry, isPersistent, uploadCount);
    }

    private static Result<GoogleSignInOutcome> GoogleSignInOutcomeResult(GoogleSignInOutcome outcome) =>
        Result<GoogleSignInOutcome>.Success(outcome);

    private static UserDto ToDto(ApplicationUser user, string role, Specialization? specialization, DateTimeOffset now, int uploadCount = 0, bool isGoogleAccount = false)
    {
        var (level, isGraduated, graduationYear) = CourseHub.Domain.Helpers.AcademicLevelHelper.Describe(user.EnrollmentYear, now);
        var spec = specialization is null ? null : new SpecializationSummary(specialization.Id, specialization.Name, specialization.Code);
        var displayRole = role == Domain.Constants.Roles.CohortAdmin ? Domain.Constants.Roles.Admin : role;
        var scope = role == Domain.Constants.Roles.CohortAdmin ? "Cohort" : role == Domain.Constants.Roles.Admin ? "System" : null;
        return new UserDto(user.Id, user.FullName, user.Email ?? string.Empty, displayRole, user.StudentCode, user.EnrollmentYear, level, spec, scope, uploadCount, user.PasswordHash is not null, isGoogleAccount,
            isGraduated || role == Domain.Constants.Roles.Graduated,
            isGraduated ? graduationYear : (role == Domain.Constants.Roles.Graduated && user.EnrollmentYear.HasValue ? (short)(user.EnrollmentYear.Value + CourseHub.Domain.Helpers.AcademicLevelHelper.MaxLevel) : null));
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


