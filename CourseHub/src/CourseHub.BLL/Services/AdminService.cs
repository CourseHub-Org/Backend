using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using CourseHub.BLL.Abstractions;
using CourseHub.BLL.Abstractions.Repositories;
using CourseHub.BLL.DTOs.Auth;
using CourseHub.BLL.Results;
using CourseHub.Domain.Constants;
using CourseHub.Domain.Entities;
using CourseHub.Domain.Helpers;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using CourseHub.BLL.Validators;

namespace CourseHub.BLL.Services;

public sealed class AdminService(
    UserManager<ApplicationUser> users,
    IUnitOfWork work,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IFileStorage storage,
    Microsoft.Extensions.Logging.ILogger<AdminService> logger) : IAdminService
{
    private const string CohortSuperAdminClaimType = "coursehub:cohort-super-admin";

    public async Task<Result<UserDto>> CreateCohortAdminAsync(CreateCohortAdminRequest request, CancellationToken ct)
    {
        if (!currentUser.IsAdmin) return Error.Forbidden();
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(request.FullName) || request.FullName.Trim().Length is < 3 or > 150)
            errors["fullName"] = ["Full name must be between 3 and 150 characters."];
        var email = request.Email?.Trim().ToLowerInvariant() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(email) || !new EmailAddressAttribute().IsValid(email) || !GmailAddress.IsValid(email))
            errors["email"] = ["A valid Gmail address ending with @gmail.com is required."];
        else if (await work.Users.IsEmailBlacklistedAsync(email.ToUpperInvariant(), ct))
            errors["email"] = ["This email is blocked from creating accounts."];
        if (string.IsNullOrWhiteSpace(request.Password) || request.Password.Length < 8)
            errors["password"] = ["Password must contain at least 8 characters."];
        if (string.IsNullOrWhiteSpace(request.StudentCode) || !System.Text.RegularExpressions.Regex.IsMatch(request.StudentCode, @"^\d{8}$"))
            errors["studentCode"] = ["Student code must be exactly 8 digits."];
        if (request.EnrollmentYear is < 2015 || request.EnrollmentYear > timeProvider.GetUtcNow().Year)
            errors["enrollmentYear"] = ["Enrollment year is outside the accepted range."];
        else if (request.StudentCode is { Length: 8 } && !request.StudentCode.StartsWith((request.EnrollmentYear % 100).ToString("D2", System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal))
            errors["studentCode"] = ["The first two student code digits must match the last two digits of the enrollment year."];
        if (request.SpecializationId <= 0)
            errors["specializationId"] = ["A valid specialization is required."];
        if (errors.Count > 0) return Error.Validation(errors);
        var specialization = await work.Specializations.GetByIdAsync(request.SpecializationId, ct);
        if (specialization is null || !specialization.IsActive)
            return Error.NotFound(ErrorCodes.SpecializationNotFound, "The selected specialization was not found.");
        if (await users.FindByEmailAsync(email) is not null)
            return Error.Conflict(ErrorCodes.EmailTaken, "An account with this email already exists.");
        if (await work.Users.StudentCodeExistsAsync(request.StudentCode, ct))
            return Error.Conflict(ErrorCodes.StudentCodeTaken, "A student with this code already exists.");

        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            FullName = request.FullName.Trim(),
            StudentCode = request.StudentCode,
            EnrollmentYear = request.EnrollmentYear,
            SpecializationId = specialization.Id,
            IsActive = true,
            CreatedAt = timeProvider.GetUtcNow().UtcDateTime
        };
        var created = await users.CreateAsync(user, request.Password);
        if (!created.Succeeded)
            return Error.Validation(created.Errors.GroupBy(x => x.Code).ToDictionary(g => g.Key, g => g.Select(x => x.Description).ToArray()));

        var assigned = await users.AddToRoleAsync(user, Roles.CohortAdmin);
        if (!assigned.Succeeded)
        {
            await users.DeleteAsync(user);
            return Error.Unexpected();
        }

        return ToDto(user, Roles.CohortAdmin, specialization);
    }

    public async Task<Result<ManagedStudentDto>> CreateVerifiedStudentAsync(CreateVerifiedStudentRequest request, CancellationToken ct)
    {
        if (!currentUser.IsAdmin || currentUser.IsCohortAdmin) return Error.Forbidden();
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(request.FullName) || request.FullName.Trim().Length is < 3 or > 150)
            errors["fullName"] = ["Full name must be between 3 and 150 characters."];
        var email = request.Email?.Trim().ToLowerInvariant() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(email) || !new EmailAddressAttribute().IsValid(email) || !GmailAddress.IsValid(email))
            errors["email"] = ["A valid Gmail address ending with @gmail.com is required."];
        else if (await work.Users.IsEmailBlacklistedAsync(email.ToUpperInvariant(), ct))
            errors["email"] = ["This email is blocked from creating accounts."];
        if (string.IsNullOrWhiteSpace(request.Password) || request.Password.Length < 8)
            errors["password"] = ["Password must contain at least 8 characters."];
        else if (!System.Text.RegularExpressions.Regex.IsMatch(request.Password, "\\A[A-Za-z]", System.Text.RegularExpressions.RegexOptions.CultureInvariant))
            errors["password"] = ["The password must start with an English letter."];
        if (string.IsNullOrWhiteSpace(request.StudentCode) || !System.Text.RegularExpressions.Regex.IsMatch(request.StudentCode, @"^\d{8}$"))
            errors["studentCode"] = ["Student code must be exactly 8 digits."];
        if (request.EnrollmentYear is < 2015 || request.EnrollmentYear > timeProvider.GetUtcNow().Year)
            errors["enrollmentYear"] = ["Enrollment year is outside the accepted range."];
        else if (request.StudentCode is { Length: 8 } && !request.StudentCode.StartsWith((request.EnrollmentYear % 100).ToString("D2", System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal))
            errors["studentCode"] = ["The first two student code digits must match the last two digits of the enrollment year."];
        if (errors.Count > 0) return Error.Validation(errors);

        var now = timeProvider.GetUtcNow();
        var (levelValue, isGraduated, graduationYear) = AcademicLevelHelper.Describe(request.EnrollmentYear, now);
        var level = levelValue ?? 1;
        Specialization? specialization = null;
        if (level >= 3)
        {
            if (request.SpecializationId is null or <= 0)
                return Error.Validation(new Dictionary<string, string[]> { ["specializationId"] = ["Choose a specialization for years 3 and 4."] });
            specialization = await work.Specializations.GetByIdAsync(request.SpecializationId.Value, ct);
            if (specialization is null || !specialization.IsActive || string.Equals(specialization.Code, "GEN", StringComparison.OrdinalIgnoreCase))
                return Error.NotFound(ErrorCodes.SpecializationNotFound, "Choose an active specialization available for years 3 and 4.");
        }

        if (await users.FindByEmailAsync(email) is not null)
            return Error.Conflict(ErrorCodes.EmailTaken, "An account with this email already exists.");
        if (await work.Users.StudentCodeExistsAsync(request.StudentCode, ct))
            return Error.Conflict(ErrorCodes.StudentCodeTaken, "A student with this code already exists.");

        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            FullName = request.FullName.Trim(),
            StudentCode = request.StudentCode.Trim(),
            EnrollmentYear = request.EnrollmentYear,
            SpecializationId = specialization?.Id,
            IsActive = true,
            CreatedAt = now.UtcDateTime
        };
        var created = await users.CreateAsync(user, request.Password);
        if (!created.Succeeded)
            return Error.Validation(created.Errors.GroupBy(x => x.Code).ToDictionary(g => g.Key, g => g.Select(x => x.Description).ToArray()));

        var assigned = await users.AddToRoleAsync(user, Roles.Student);
        if (!assigned.Succeeded)
        {
            await users.DeleteAsync(user);
            return Error.Unexpected();
        }

        var spec = specialization is null ? null : new SpecializationSummary(specialization.Id, specialization.Name, specialization.Code);
        return Result<ManagedStudentDto>.Success(new ManagedStudentDto(
            user.Id, user.FullName, user.Email ?? string.Empty, user.StudentCode ?? string.Empty,
            user.EnrollmentYear ?? 0, level, user.IsActive, 0, spec, user.IsBanned, user.IsIpBanned, false, null,
            isGraduated, graduationYear, Roles.Student));
    }

    public async Task<Result<UserDto>> PromoteStudentToCohortAdminAsync(PromoteCohortAdminRequest request, CancellationToken ct)
    {
        if (!currentUser.IsAdmin) return Error.Forbidden();
        var code = request.StudentCode?.Trim() ?? string.Empty;
        if (!System.Text.RegularExpressions.Regex.IsMatch(code, @"^\d{8}$"))
            return Error.Validation(new Dictionary<string, string[]> { ["studentCode"] = ["Student code must be exactly 8 digits."] });

        var student = await work.Users.FindByStudentCodeAsync(code, ct);
        if (student is null || !student.EmailConfirmed)
            return Error.NotFound(ErrorCodes.NotFound, "No student was found with this code.");
        var isStudent = await users.IsInRoleAsync(student, Roles.Student);
        var isGraduatedRole = await users.IsInRoleAsync(student, Roles.Graduated);
        if (!isStudent && !isGraduatedRole)
            return Error.NotFound(ErrorCodes.NotFound, "No student was found with this code.");
        if (await users.IsInRoleAsync(student, Roles.CohortAdmin))
            return Error.Conflict("already_cohort_admin", "This student is already a cohort administrator.");

        var previousRole = isGraduatedRole ? Roles.Graduated : Roles.Student;
        var added = await users.AddToRoleAsync(student, Roles.CohortAdmin);
        if (!added.Succeeded) return Error.Unexpected();
        var removed = await users.RemoveFromRoleAsync(student, previousRole);
        if (!removed.Succeeded)
        {
            await users.RemoveFromRoleAsync(student, Roles.CohortAdmin);
            return Error.Unexpected();
        }

        if (!await RevokeSessionsAsync(student, ct)) return Error.Unexpected();

        var profile = await work.Users.GetWithSpecializationAsync(student.Id, ct);
        return ToDto(profile ?? student, Roles.CohortAdmin, profile?.Specialization ?? student.Specialization);
    }

    public async Task<Result> DemoteCohortAdminAsync(string adminId, CancellationToken ct)
    {
        if (!currentUser.IsAdmin || currentUser.IsCohortAdmin) return Error.Forbidden();
        var admin = await users.FindByIdAsync(adminId);
        if (admin is null || !await users.IsInRoleAsync(admin, Roles.CohortAdmin))
            return Error.NotFound(ErrorCodes.NotFound, "The cohort administrator was not found.");

        var addedStudentRole = false;
        if (!await users.IsInRoleAsync(admin, Roles.Student))
        {
            var added = await users.AddToRoleAsync(admin, Roles.Student);
            if (!added.Succeeded) return Error.Unexpected();
            addedStudentRole = true;
        }
        var removed = await users.RemoveFromRoleAsync(admin, Roles.CohortAdmin);
        if (!removed.Succeeded)
        {
            if (addedStudentRole) await users.RemoveFromRoleAsync(admin, Roles.Student);
            return Error.Unexpected();
        }
        if (!admin.EmailConfirmed)
        {
            admin.EmailConfirmed = true;
            if (!(await users.UpdateAsync(admin)).Succeeded) return Error.Unexpected();
        }
        if (!await RevokeSessionsAsync(admin, ct)) return Error.Unexpected();
        return Result.Success();
    }

    public async Task<Result> PromoteCohortAdminToSystemAdminAsync(string adminId, CancellationToken ct)
    {
        if (!currentUser.IsAdmin || currentUser.IsCohortAdmin) return Error.Forbidden();
        if (string.Equals(currentUser.UserId, adminId, StringComparison.Ordinal))
            return Error.Conflict("cannot_change_own_role", "You cannot change your own administrator scope.");

        var admin = await users.FindByIdAsync(adminId);
        if (admin is null || !await users.IsInRoleAsync(admin, Roles.CohortAdmin))
            return Error.NotFound(ErrorCodes.NotFound, "The cohort administrator was not found.");

        var claim = new Claim(CohortSuperAdminClaimType, "true");
        var markerAdded = await users.AddClaimAsync(admin, claim);
        if (!markerAdded.Succeeded) return Error.Unexpected();

        var systemRoleAdded = await users.AddToRoleAsync(admin, Roles.Admin);
        if (!systemRoleAdded.Succeeded)
        {
            await users.RemoveClaimAsync(admin, claim);
            return Error.Unexpected();
        }

        var cohortRoleRemoved = await users.RemoveFromRoleAsync(admin, Roles.CohortAdmin);
        if (!cohortRoleRemoved.Succeeded)
        {
            await users.RemoveFromRoleAsync(admin, Roles.Admin);
            await users.RemoveClaimAsync(admin, claim);
            return Error.Unexpected();
        }

        if (!await RevokeSessionsAsync(admin, ct)) return Error.Unexpected();

        return Result.Success();
    }

    public async Task<Result> DemoteSystemAdminToCohortAdminAsync(string adminId, CancellationToken ct)
    {
        if (!currentUser.IsAdmin || currentUser.IsCohortAdmin) return Error.Forbidden();
        if (string.Equals(currentUser.UserId, adminId, StringComparison.Ordinal))
            return Error.Conflict("cannot_change_own_role", "You cannot change your own administrator scope.");

        var admin = await users.FindByIdAsync(adminId);
        if (admin is null || !await users.IsInRoleAsync(admin, Roles.Admin))
            return Error.NotFound(ErrorCodes.NotFound, "The system administrator was not found.");

        var claims = await users.GetClaimsAsync(admin);
        var marker = claims.FirstOrDefault(x => x.Type == CohortSuperAdminClaimType && x.Value == "true");
        if (marker is null)
            return Error.Conflict("not_cohort_super_admin", "This system administrator was not promoted from a cohort administrator.");

        var cohortRoleAdded = await users.AddToRoleAsync(admin, Roles.CohortAdmin);
        if (!cohortRoleAdded.Succeeded) return Error.Unexpected();

        var systemRoleRemoved = await users.RemoveFromRoleAsync(admin, Roles.Admin);
        if (!systemRoleRemoved.Succeeded)
        {
            await users.RemoveFromRoleAsync(admin, Roles.CohortAdmin);
            return Error.Unexpected();
        }

        var markerRemoved = await users.RemoveClaimAsync(admin, marker);
        if (!markerRemoved.Succeeded)
        {
            await users.AddToRoleAsync(admin, Roles.Admin);
            await users.RemoveFromRoleAsync(admin, Roles.CohortAdmin);
            return Error.Unexpected();
        }

        if (!await RevokeSessionsAsync(admin, ct)) return Error.Unexpected();

        return Result.Success();
    }

    public async Task<Result<IReadOnlyList<UserDto>>> ListCohortAdminsAsync(CancellationToken ct)
    {
        if (!currentUser.IsAdmin && !currentUser.IsCohortAdmin) return Error.Forbidden();
        if (currentUser.IsCohortAdmin && !currentUser.EnrollmentYear.HasValue) return Error.Forbidden();

        var admins = await users.GetUsersInRoleAsync(Roles.CohortAdmin);
        var cohortScopes = admins.Select(x => x.Id).ToHashSet(StringComparer.Ordinal);
        if (currentUser.IsAdmin)
        {
            var systemAdmins = await users.GetUsersInRoleAsync(Roles.Admin);
            foreach (var systemAdmin in systemAdmins)
            {
                if (cohortScopes.Contains(systemAdmin.Id)) continue;
                var claims = await users.GetClaimsAsync(systemAdmin);
                if (claims.Any(x => x.Type == CohortSuperAdminClaimType && x.Value == "true"))
                {
                    admins.Add(systemAdmin);
                    cohortScopes.Add(systemAdmin.Id);
                }
            }
        }
        if (currentUser.IsCohortAdmin)
            admins = admins.Where(admin => admin.EnrollmentYear == currentUser.EnrollmentYear).ToList();
        var counts = await work.Users.GetUploadCountsAsync(admins.Select(x => x.Id).ToArray(), ct);
        var result = new List<UserDto>(admins.Count);
        foreach (var admin in admins.OrderBy(x => x.EnrollmentYear).ThenBy(x => x.FullName))
        {
            var profile = await work.Users.GetWithSpecializationAsync(admin.Id, ct);
            var user = profile ?? admin;
            var role = await users.IsInRoleAsync(user, Roles.Admin) ? Roles.Admin : Roles.CohortAdmin;
            result.Add(ToDto(user, role, user.Specialization, counts.GetValueOrDefault(user.Id)));
        }

        return Result<IReadOnlyList<UserDto>>.Success(result);
    }

    public async Task<Result<IReadOnlyList<ManagedStudentDto>>> ListStudentsAsync(short? enrollmentYear, CancellationToken ct)
    {
        if (!currentUser.IsAdmin && !currentUser.IsCohortAdmin) return Error.Forbidden();
        if (currentUser.IsCohortAdmin)
        {
            if (!currentUser.EnrollmentYear.HasValue) return Error.Forbidden();
            enrollmentYear = currentUser.EnrollmentYear;
        }
        var rows = await work.Users.ListStudentsAsync(enrollmentYear, ct);
        var counts = await work.Users.GetUploadCountsAsync(rows.Select(x => x.Id).ToArray(), ct);
        var graduatedIds = (await users.GetUsersInRoleAsync(Roles.Graduated)).Select(x => x.Id).ToHashSet(StringComparer.Ordinal);
        var now = timeProvider.GetUtcNow();
        IReadOnlyList<ManagedStudentDto> result = rows.Select(user =>
        {
            var (levelValue, isGraduated, graduationYear) = AcademicLevelHelper.Describe(user.EnrollmentYear, now);
            var specialization = user.Specialization is null ? null : new SpecializationSummary(
                user.Specialization.Id, user.Specialization.Name, user.Specialization.Code);
            var role = graduatedIds.Contains(user.Id) ? Roles.Graduated : Roles.Student;
            return new ManagedStudentDto(user.Id, user.FullName, user.Email ?? string.Empty,
                user.StudentCode ?? string.Empty, user.EnrollmentYear ?? 0, levelValue ?? 1, user.IsActive,
                counts.GetValueOrDefault(user.Id), specialization, user.IsBanned, user.IsIpBanned,
                !string.IsNullOrWhiteSpace(user.LastKnownIpAddress), currentUser.IsAdmin ? user.LastKnownIpAddress : null,
                isGraduated || role == Roles.Graduated,
                isGraduated ? graduationYear : (user.EnrollmentYear.HasValue ? (short)(user.EnrollmentYear.Value + AcademicLevelHelper.MaxLevel) : null),
                role);
        }).ToArray();
        return Result<IReadOnlyList<ManagedStudentDto>>.Success(result);
    }

    public async Task<Result<IReadOnlyList<UnverifiedAccountDto>>> ListUnverifiedAccountsAsync(CancellationToken ct)
    {
        if (!currentUser.IsAdmin || currentUser.IsCohortAdmin) return Error.Forbidden();
        var rows = await work.Users.ListUnverifiedStudentAccountsAsync(ct);
        IReadOnlyList<UnverifiedAccountDto> result = rows.Select(user => new UnverifiedAccountDto(
            user.Id, user.FullName, user.Email ?? string.Empty, user.StudentCode, user.EnrollmentYear,
            user.CreatedAt, user.PasswordHash is not null, user.IsBanned)).ToArray();
        return Result<IReadOnlyList<UnverifiedAccountDto>>.Success(result);
    }

    public async Task<Result> VerifyUnverifiedAccountAsync(string userId, CancellationToken ct)
    {
        if (!currentUser.IsAdmin || currentUser.IsCohortAdmin) return Error.Forbidden();
        var user = await users.FindByIdAsync(userId);
        if (user is null || user.EmailConfirmed || string.IsNullOrWhiteSpace(user.StudentCode))
            return Error.NotFound(ErrorCodes.NotFound, "The unverified student account was not found.");
        await using var transaction = await work.BeginTransactionAsync(ct);
        user.EmailConfirmed = true;
        var updated = await users.UpdateAsync(user);
        if (!updated.Succeeded) return Error.Unexpected();
        if (!await users.IsInRoleAsync(user, Roles.Student))
        {
            var assigned = await users.AddToRoleAsync(user, Roles.Student);
            if (!assigned.Succeeded) return Error.Unexpected();
        }
        await transaction.CommitAsync(ct);
        return Result.Success();
    }

    public async Task<Result> DeleteUnverifiedAccountAsync(string userId, CancellationToken ct)
    {
        if (!currentUser.IsAdmin || currentUser.IsCohortAdmin) return Error.Forbidden();
        var user = await users.FindByIdAsync(userId);
        if (user is null || user.EmailConfirmed || string.IsNullOrWhiteSpace(user.StudentCode))
            return Error.NotFound(ErrorCodes.NotFound, "The unverified student account was not found.");
        await using var transaction = await work.BeginTransactionAsync(ct);
        if (!string.IsNullOrWhiteSpace(user.Email))
        {
            var email = user.Email.Trim().ToUpperInvariant();
            if (user.IsBanned)
                await work.Users.AddBlacklistedEmailAsync(email, timeProvider.GetUtcNow().UtcDateTime, ct);
            else
                await work.Users.RemoveBlacklistedEmailAsync(email, ct);
        }
        var deleted = await users.DeleteAsync(user);
        if (!deleted.Succeeded) return Error.Unexpected();
        await transaction.CommitAsync(ct);
        return Result.Success();
    }

    public async Task<Result<IReadOnlyList<BlockedRegistrationEmailDto>>> ListBlockedRegistrationEmailsAsync(CancellationToken ct)
    {
        if (!currentUser.IsAdmin || currentUser.IsCohortAdmin) return Error.Forbidden();
        var emails = await work.Users.ListBlacklistedEmailsAsync(ct);
        return Result<IReadOnlyList<BlockedRegistrationEmailDto>>.Success(emails
            .Select(item => new BlockedRegistrationEmailDto(item.NormalizedEmail.ToLowerInvariant(), item.BlacklistedAtUtc))
            .ToArray());
    }

    public async Task<Result> ReleaseBlockedRegistrationEmailAsync(string email, CancellationToken ct)
    {
        if (!currentUser.IsAdmin || currentUser.IsCohortAdmin) return Error.Forbidden();
        var trimmedEmail = email?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmedEmail) || trimmedEmail.Length > 254)
            return Error.Validation(new Dictionary<string, string[]> { ["email"] = ["Select an email from the blocked registration list."] });
        var normalizedEmail = trimmedEmail.ToUpperInvariant();
        await work.Users.RemoveBlacklistedEmailAsync(normalizedEmail, ct);
        return Result.Success();
    }

    public async Task<Result<ManagedStudentDto>> GetStudentAsync(string studentId, CancellationToken ct)
    {
        if (!currentUser.IsAdmin && !currentUser.IsCohortAdmin) return Error.Forbidden();
        var student = await users.FindByIdAsync(studentId);
        if (student is null || !student.EmailConfirmed)
            return Error.NotFound(ErrorCodes.NotFound, "The student was not found.");
        var isGraduatedRole = await users.IsInRoleAsync(student, Roles.Graduated);
        if (!isGraduatedRole && !await users.IsInRoleAsync(student, Roles.Student))
            return Error.NotFound(ErrorCodes.NotFound, "The student was not found.");
        if (currentUser.IsCohortAdmin && (!currentUser.EnrollmentYear.HasValue || student.EnrollmentYear != currentUser.EnrollmentYear))
            return Error.NotFound(ErrorCodes.NotFound, "The student was not found.");

        var profile = await work.Users.GetWithSpecializationAsync(student.Id, ct);
        var user = profile ?? student;
        var now = timeProvider.GetUtcNow();
        var (levelValue, isGraduated, graduationYear) = AcademicLevelHelper.Describe(user.EnrollmentYear, now);
        var specialization = user.Specialization is null ? null : new SpecializationSummary(
            user.Specialization.Id, user.Specialization.Name, user.Specialization.Code);
        var uploadCount = await work.Users.CountUploadedResourcesAsync(user.Id, ct);
        var role = isGraduatedRole ? Roles.Graduated : Roles.Student;
        return Result<ManagedStudentDto>.Success(new ManagedStudentDto(
            user.Id, user.FullName, user.Email ?? string.Empty, user.StudentCode ?? string.Empty,
            user.EnrollmentYear ?? 0, levelValue ?? 1, user.IsActive, uploadCount, specialization, user.IsBanned, user.IsIpBanned,
            !string.IsNullOrWhiteSpace(user.LastKnownIpAddress), currentUser.IsAdmin ? user.LastKnownIpAddress : null,
            isGraduated || isGraduatedRole,
            isGraduated ? graduationYear : (isGraduatedRole && user.EnrollmentYear.HasValue ? (short)(user.EnrollmentYear.Value + AcademicLevelHelper.MaxLevel) : null),
            role));
    }

    public async Task<Result> SetStudentActiveAsync(string studentId, bool isActive, CancellationToken ct)
    {
        if (!currentUser.IsAdmin && !currentUser.IsCohortAdmin) return Error.Forbidden();
        var student = await users.FindByIdAsync(studentId);
        if (student is null || !student.EmailConfirmed || (!await users.IsInRoleAsync(student, Roles.Student) && !await users.IsInRoleAsync(student, Roles.Graduated)))
            return Error.NotFound(ErrorCodes.NotFound, "The student was not found.");
        if (currentUser.IsCohortAdmin && (!currentUser.EnrollmentYear.HasValue || student.EnrollmentYear != currentUser.EnrollmentYear))
            return Error.NotFound(ErrorCodes.NotFound, "The student was not found.");
        student.IsActive = isActive;
        var result = await users.UpdateAsync(student);
        if (!result.Succeeded) return Error.Unexpected();
        if (!await RevokeSessionsAsync(student, ct)) return Error.Unexpected();
        return Result.Success();
    }

    public async Task<Result> SetStudentBanAsync(string studentId, bool isBanned, bool banIp, CancellationToken ct)
    {
        if (!currentUser.IsAdmin || currentUser.IsCohortAdmin) return Error.Forbidden();
        var student = await users.FindByIdAsync(studentId);
        if (student is null || !student.EmailConfirmed || (!await users.IsInRoleAsync(student, Roles.Student) && !await users.IsInRoleAsync(student, Roles.Graduated)))
            return Error.NotFound(ErrorCodes.NotFound, "The student was not found.");

        if (isBanned && banIp && string.IsNullOrWhiteSpace(student.LastKnownIpAddress))
            return Error.Validation(new Dictionary<string, string[]> { ["ipAddress"] = ["This account has no recorded IP address yet. The account can still be banned without an IP block."] });

        student.IsBanned = isBanned;
        student.IsIpBanned = isBanned && banIp;
        var result = await users.UpdateAsync(student);
        if (!result.Succeeded) return Error.Unexpected();
        if (!isBanned && !string.IsNullOrWhiteSpace(student.Email))
            await work.Users.RemoveBlacklistedEmailAsync(student.Email.Trim().ToUpperInvariant(), ct);
        if (!await RevokeSessionsAsync(student, ct)) return Error.Unexpected();
        return Result.Success();
    }

    public async Task<Result> DeleteStudentAsync(string studentId, CancellationToken ct)
    {
        if (!currentUser.IsAdmin || currentUser.IsCohortAdmin) return Error.Forbidden();
        var student = await users.FindByIdAsync(studentId);
        if (student is null || !student.EmailConfirmed || (!await users.IsInRoleAsync(student, Roles.Student) && !await users.IsInRoleAsync(student, Roles.Graduated)))
            return Error.NotFound(ErrorCodes.NotFound, "The student was not found.");

        var resources = await work.Resources.ListByUploaderAsync(student.Id, ct);
        var storedFiles = resources.Where(resource => resource.ExternalUrl is null).Select(resource => resource.StoredFileName).ToArray();
        await using (var transaction = await work.BeginTransactionAsync(ct))
        {
            await work.Resources.DetachChildrenAsync(resources.Select(resource => resource.Id).ToArray(), ct);
            await work.SaveChangesAsync(ct);
            if (!string.IsNullOrWhiteSpace(student.Email))
            {
                var email = student.Email.Trim().ToUpperInvariant();
                if (student.IsBanned)
                    await work.Users.AddBlacklistedEmailAsync(email, timeProvider.GetUtcNow().UtcDateTime, ct);
                else
                    await work.Users.RemoveBlacklistedEmailAsync(email, ct);
            }
            foreach (var resource in resources) work.Resources.Remove(resource);
            var deleted = await users.DeleteAsync(student);
            if (!deleted.Succeeded) return Error.Unexpected();
            await transaction.CommitAsync(ct);
        }

        foreach (var storedFile in storedFiles)
        {
            try { await storage.DeleteAsync(storedFile, ct); }
            catch (Exception ex) { logger.LogWarning(ex, "Could not remove stored file {StoredFile} for deleted student {StudentId}", storedFile, studentId); }
        }
        return Result.Success();
    }

    private UserDto ToDto(ApplicationUser user, string role, Specialization? specialization, int uploadedFileCount = 0)
    {
        var now = timeProvider.GetUtcNow();
        var (level, isGraduated, graduationYear) = AcademicLevelHelper.Describe(user.EnrollmentYear, now);
        var spec = specialization is null ? null : new SpecializationSummary(specialization.Id, specialization.Name, specialization.Code);
        var displayRole = role == Roles.CohortAdmin ? Roles.Admin : role;
        var scope = role == Roles.CohortAdmin ? "Cohort" : role == Roles.Admin ? "System" : null;
        return new UserDto(user.Id, user.FullName, user.Email ?? string.Empty, displayRole,
            user.StudentCode, user.EnrollmentYear, level, spec, scope, uploadedFileCount,
            user.PasswordHash is not null, false, isGraduated, graduationYear);
    }

    private async Task<bool> RevokeSessionsAsync(ApplicationUser user, CancellationToken ct)
    {
        await work.Users.RemoveAllRefreshTokensAsync(user.Id, ct);
        await users.RemoveAuthenticationTokenAsync(user, "CourseHub", "refreshToken");
        return (await users.UpdateSecurityStampAsync(user)).Succeeded;
    }
}
