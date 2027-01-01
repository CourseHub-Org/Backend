using CourseHub.BLL.Abstractions;
using CourseHub.BLL.Abstractions.Repositories;
using CourseHub.BLL.DTOs.Auth;
using CourseHub.BLL.DTOs.Resources;
using CourseHub.BLL.Results;
using CourseHub.Domain.Constants;
using CourseHub.Domain.Entities;
using CourseHub.Domain.Helpers;
using Microsoft.AspNetCore.Identity;

namespace CourseHub.BLL.Services;

public sealed class ProfileService(UserManager<ApplicationUser> users, IUnitOfWork work, TimeProvider timeProvider) : IProfileService
{
    public async Task<Result<PublicProfileDto>> GetAsync(string userId, CancellationToken ct)
    {
        var user = await users.FindByIdAsync(userId);
        if (user is null) return Error.NotFound("profile_not_found", "The profile was not found.");

        var profile = await work.Users.GetWithSpecializationAsync(userId, ct) ?? user;
        var resources = await work.Resources.ListByUploaderWithDetailsAsync(userId, ct);
        var (level, isGraduated, graduationYear) = AcademicLevelHelper.Describe(profile.EnrollmentYear, timeProvider.GetUtcNow());
        var isGraduatedRole = await users.IsInRoleAsync(profile, Roles.Graduated);
        var specialization = profile.Specialization is null
            ? null
            : new SpecializationSummary(profile.Specialization.Id, profile.Specialization.Name, profile.Specialization.Code);
        var profileUserIds = resources.SelectMany(resource => new[] { resource.UploadedById, resource.ApprovedById })
            .OfType<string>().Append(userId).Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal).ToArray();
        var adminBadges = await work.Users.GetPublicAdminBadgesAsync(profileUserIds, ct);
        var adminBadge = adminBadges.GetValueOrDefault(userId);
        var files = resources.Select(resource => new ResourceDto(
            resource.Id, resource.Title, resource.Description, resource.Category, resource.AcademicYear,
            resource.OriginalFileName, resource.FileSize, resource.UploadedAt,
            new ResourceUploaderDto(resource.UploadedById, resource.UploadedBy.FullName, adminBadge),
            new ResourceSubjectDto(resource.Subject.Id, resource.Subject.Code, resource.Subject.Name), resource.ContentType, resource.ParentResourceId, resource.ExternalUrl,
            resource.ApprovedBy is null ? null : new ResourceUploaderDto(resource.ApprovedBy.Id, resource.ApprovedBy.FullName, adminBadges.GetValueOrDefault(resource.ApprovedBy.Id)), resource.IsWebOnly)).ToArray();

        return new PublicProfileDto(profile.Id, profile.FullName, profile.Email ?? string.Empty, profile.StudentCode,
            profile.EnrollmentYear, level, specialization, files.Length, files, adminBadge,
            isGraduated || isGraduatedRole,
            isGraduated ? graduationYear : (isGraduatedRole && profile.EnrollmentYear.HasValue ? (short)(profile.EnrollmentYear.Value + AcademicLevelHelper.MaxLevel) : null));
    }

    public async Task<Result<UploadQuotaDto>> GetUploadQuotaAsync(string userId, CancellationToken ct)
    {
        if (await users.FindByIdAsync(userId) is null) return Error.NotFound("profile_not_found", "The profile was not found.");
        var usedBytes = await work.Resources.SumFileSizesByUploaderAsync(userId, ct);
        return new UploadQuotaDto(usedBytes, Limits.MaxUserUploadBytes);
    }
}
