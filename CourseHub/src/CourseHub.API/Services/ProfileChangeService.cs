using System.Text.RegularExpressions;
using CourseHub.BLL.Abstractions;
using CourseHub.BLL.DTOs.Common;
using CourseHub.BLL.Results;
using CourseHub.DAL;
using CourseHub.Domain.Constants;
using CourseHub.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CourseHub.Services;

public sealed record ProfileChangeRequestInput(string? FullName, string? StudentCode, int? SpecializationId);

public sealed record ProfileChangeItemDto(
    int Id,
    string UserId,
    string UserEmail,
    string PreviousFullName,
    string? PreviousStudentCode,
    int? PreviousSpecializationId,
    string? PreviousSpecializationName,
    string? RequestedFullName,
    string? RequestedStudentCode,
    int? RequestedSpecializationId,
    string? RequestedSpecializationName,
    string Status,
    string? ReviewedById,
    string? ReviewedByName,
    string? RejectionReason,
    DateTime CreatedAtUtc,
    DateTime? ReviewedAtUtc,
    int ChangeNumber,
    int ApprovedChangesCount,
    int TotalRequestsCount);

public sealed class ProfileChangeService(
    AppDbContext db,
    ICurrentUser currentUser,
    NotificationService notifications,
    TimeProvider timeProvider)
{
    public async Task<Result<ProfileChangeItemDto>> CreateAsync(string userId, ProfileChangeRequestInput input, CancellationToken ct)
    {
        var user = await db.Users.Include(x => x.Specialization).SingleOrDefaultAsync(x => x.Id == userId, ct);
        if (user is null) return Error.NotFound(ErrorCodes.NotFound, "Account not found.");

        if (await db.ProfileChangeRequests.AnyAsync(x => x.UserId == userId && x.Status == ChangeStatus.Pending, ct))
            return Error.Conflict("profile_change_pending", "You already have a pending profile change request.");

        var nextFullName = string.IsNullOrWhiteSpace(input.FullName) ? null : input.FullName.Trim();
        var nextStudentCode = string.IsNullOrWhiteSpace(input.StudentCode) ? null : input.StudentCode.Trim();
        var nextSpecId = input.SpecializationId;

        var changingName = nextFullName is not null && !string.Equals(nextFullName, user.FullName, StringComparison.Ordinal);
        var changingCode = nextStudentCode is not null && !string.Equals(nextStudentCode, user.StudentCode, StringComparison.Ordinal);
        var changingSpec = nextSpecId.HasValue && nextSpecId.Value > 0 && nextSpecId.Value != user.SpecializationId;

        if (!changingName && !changingCode && !changingSpec)
            return Error.Validation(new Dictionary<string, string[]> { ["request"] = ["Change at least one field before submitting."] });

        var errors = new Dictionary<string, string[]>();
        if (changingName)
        {
            if (nextFullName!.Length is < 3 or > 150 ||
                !Regex.IsMatch(nextFullName, @"\A(?=[\p{L}\p{Nd} ]*\p{L})[\p{L}\p{Nd}]+(?: [\p{L}\p{Nd}]+)*\z", RegexOptions.CultureInvariant))
                errors["fullName"] = ["The full name must be 3-150 characters containing letters, numbers, and spaces."];
        }

        if (changingCode)
        {
            if (!Regex.IsMatch(nextStudentCode!, @"\A[0-9]{8}\z"))
                errors["studentCode"] = ["Student code must be exactly 8 digits."];
            else if (user.EnrollmentYear.HasValue &&
                !nextStudentCode!.StartsWith((user.EnrollmentYear.Value % 100).ToString("D2", System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal))
                errors["studentCode"] = ["The first two student code digits must match the last two digits of your enrollment year."];
            else if (await db.Users.AnyAsync(x => x.StudentCode == nextStudentCode && x.Id != userId, ct))
                return Error.Conflict(ErrorCodes.StudentCodeTaken, "A student with this code already exists.");
        }

        Specialization? requestedSpec = null;
        if (changingSpec)
        {
            requestedSpec = await db.Specializations.AsNoTracking().SingleOrDefaultAsync(x => x.Id == nextSpecId!.Value && x.IsActive, ct);
            if (requestedSpec is null)
                return Error.NotFound(ErrorCodes.SpecializationNotFound, "Choose an active specialization.");
        }

        if (errors.Count > 0) return Error.Validation(errors);

        var entity = new ProfileChangeRequest
        {
            UserId = user.Id,
            PreviousFullName = user.FullName,
            PreviousStudentCode = user.StudentCode,
            PreviousSpecializationId = user.SpecializationId,
            RequestedFullName = changingName ? nextFullName : null,
            RequestedStudentCode = changingCode ? nextStudentCode : null,
            RequestedSpecializationId = changingSpec ? requestedSpec!.Id : null,
            Status = ChangeStatus.Pending,
            CreatedAtUtc = timeProvider.GetUtcNow().UtcDateTime
        };

        db.ProfileChangeRequests.Add(entity);
        await db.SaveChangesAsync(ct);

        await NotifyAdminsAsync(user, entity, ct);

        var counts = await GetCountsMapAsync([user.Id], ct);
        var approved = counts.GetValueOrDefault(user.Id).Approved;
        var total = counts.GetValueOrDefault(user.Id).Total;
        return Result<ProfileChangeItemDto>.Success(new ProfileChangeItemDto(
            entity.Id, user.Id, user.Email ?? string.Empty,
            entity.PreviousFullName, entity.PreviousStudentCode, entity.PreviousSpecializationId, user.Specialization?.Name,
            entity.RequestedFullName, entity.RequestedStudentCode, entity.RequestedSpecializationId, requestedSpec?.Name,
            entity.Status.ToString(), null, null, null, entity.CreatedAtUtc, null,
            approved + 1, approved, total));
    }

    public async Task<IReadOnlyList<ProfileChangeItemDto>> ListMineAsync(string userId, CancellationToken ct)
    {
        var items = await db.ProfileChangeRequests.AsNoTracking()
            .Include(x => x.User)
            .Include(x => x.ReviewedBy)
            .Include(x => x.PreviousSpecialization)
            .Include(x => x.RequestedSpecialization)
            .Where(x => x.UserId == userId)
            .OrderByDescending(x => x.CreatedAtUtc).ThenByDescending(x => x.Id)
            .ToListAsync(ct);
        return await MapWithChangeNumbersAsync(items, ct);
    }

    public async Task<PagedResult<ProfileChangeItemDto>> ListReviewableAsync(int page, int pageSize, ChangeStatus? status, CancellationToken ct)
    {
        var query = db.ProfileChangeRequests.AsNoTracking()
            .Include(x => x.User)
            .Include(x => x.ReviewedBy)
            .Include(x => x.PreviousSpecialization)
            .Include(x => x.RequestedSpecialization)
            .AsQueryable();

        if (currentUser.IsCohortAdmin && currentUser.EnrollmentYear.HasValue)
            query = query.Where(x => x.User.EnrollmentYear == currentUser.EnrollmentYear.Value);
        else if (currentUser.IsCohortAdmin)
            return new PagedResult<ProfileChangeItemDto>([], page, pageSize, 0, 0, null);

        if (status.HasValue)
            query = query.Where(x => x.Status == status.Value);

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(x => x.CreatedAtUtc).ThenByDescending(x => x.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .ToListAsync(ct);

        var mapped = await MapWithChangeNumbersAsync(items, ct);
        return new PagedResult<ProfileChangeItemDto>(mapped, page, pageSize, total, (int)Math.Ceiling(total / (double)pageSize), null);
    }

    public async Task<Result<ProfileChangeItemDto>> ReviewAsync(int id, bool approve, string? reason, CancellationToken ct)
    {
        var entity = await db.ProfileChangeRequests
            .Include(x => x.User)
            .Include(x => x.PreviousSpecialization)
            .Include(x => x.RequestedSpecialization)
            .SingleOrDefaultAsync(x => x.Id == id, ct);

        if (entity is null) return Error.NotFound("profile_change_not_found", "Profile change request was not found.");
        if (currentUser.IsCohortAdmin && (!currentUser.EnrollmentYear.HasValue || entity.User.EnrollmentYear != currentUser.EnrollmentYear.Value))
            return Error.Forbidden();
        if (entity.Status != ChangeStatus.Pending)
            return Error.Conflict("profile_change_already_reviewed", "This request has already been reviewed.");

        var now = timeProvider.GetUtcNow().UtcDateTime;
        if (approve)
        {
            if (entity.RequestedStudentCode is not null &&
                await db.Users.AnyAsync(x => x.StudentCode == entity.RequestedStudentCode && x.Id != entity.UserId, ct))
                return Error.Conflict(ErrorCodes.StudentCodeTaken, "A student with this code already exists.");

            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            if (entity.RequestedFullName is not null) entity.User.FullName = entity.RequestedFullName;
            if (entity.RequestedStudentCode is not null) entity.User.StudentCode = entity.RequestedStudentCode;
            if (entity.RequestedSpecializationId.HasValue) entity.User.SpecializationId = entity.RequestedSpecializationId.Value;

            entity.Status = ChangeStatus.Approved;
            entity.ReviewedById = currentUser.UserId;
            entity.ReviewedAtUtc = now;
            entity.RejectionReason = null;
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);

            await notifications.CreateAsync(entity.UserId, currentUser.UserId, NotificationKind.ProfileChange,
                "تمت الموافقة على تعديل بياناتك",
                "الأدمن وافق على طلب تعديل بيانات ملفك الشخصي وتم تحديثها بنجاح.",
                "#profile", ct);
        }
        else
        {
            var trimmedReason = reason?.Trim();
            if (string.IsNullOrWhiteSpace(trimmedReason))
                return Error.Validation(new Dictionary<string, string[]> { ["reason"] = ["Enter a rejection reason."] });
            entity.Status = ChangeStatus.Rejected;
            entity.ReviewedById = currentUser.UserId;
            entity.ReviewedAtUtc = now;
            entity.RejectionReason = trimmedReason.Length > 1000 ? trimmedReason[..1000] : trimmedReason;
            await db.SaveChangesAsync(ct);

            await notifications.CreateAsync(entity.UserId, currentUser.UserId, NotificationKind.ProfileChange,
                "تم رفض طلب تعديل بياناتك",
                $"سبب الرفض: {entity.RejectionReason}",
                "#profile", ct);
        }

        var reloaded = await db.ProfileChangeRequests.AsNoTracking()
            .Include(x => x.User)
            .Include(x => x.ReviewedBy)
            .Include(x => x.PreviousSpecialization)
            .Include(x => x.RequestedSpecialization)
            .SingleAsync(x => x.Id == id, ct);
        var mapped = await MapWithChangeNumbersAsync([reloaded], ct);
        return Result<ProfileChangeItemDto>.Success(mapped[0]);
    }

    private async Task NotifyAdminsAsync(ApplicationUser requester, ProfileChangeRequest entity, CancellationToken ct)
    {
        var adminIds = await (from userRole in db.UserRoles
            join role in db.Roles on userRole.RoleId equals role.Id
            where role.Name == Roles.Admin
            select userRole.UserId).ToListAsync(ct);

        if (requester.EnrollmentYear.HasValue)
        {
            var cohortAdminIds = await (from userRole in db.UserRoles
                join role in db.Roles on userRole.RoleId equals role.Id
                join u in db.Users on userRole.UserId equals u.Id
                where role.Name == Roles.CohortAdmin && u.EnrollmentYear == requester.EnrollmentYear.Value
                select u.Id).ToListAsync(ct);
            adminIds.AddRange(cohortAdminIds);
        }

        foreach (var adminId in adminIds.Distinct(StringComparer.Ordinal).Where(id => !string.Equals(id, requester.Id, StringComparison.Ordinal)))
        {
            await notifications.CreateAsync(adminId, requester.Id, NotificationKind.ProfileChange,
                "طلب تعديل بيانات طالب",
                $"{requester.FullName} طلب تعديل بيانات حسابه.",
                "#admin/profile-changes", ct);
        }
    }

    private async Task<Dictionary<string, (int Approved, int Total)>> GetCountsMapAsync(IReadOnlyCollection<string> userIds, CancellationToken ct)
    {
        if (userIds.Count == 0) return new Dictionary<string, (int, int)>();
        var rows = await db.ProfileChangeRequests.AsNoTracking()
            .Where(x => userIds.Contains(x.UserId))
            .GroupBy(x => x.UserId)
            .Select(g => new
            {
                UserId = g.Key,
                Total = g.Count(),
                Approved = g.Count(r => r.Status == ChangeStatus.Approved)
            })
            .ToListAsync(ct);
        return rows.ToDictionary(x => x.UserId, x => (x.Approved, x.Total));
    }

    private async Task<IReadOnlyList<ProfileChangeItemDto>> MapWithChangeNumbersAsync(IReadOnlyList<ProfileChangeRequest> items, CancellationToken ct)
    {
        if (items.Count == 0) return [];
        var userIds = items.Select(x => x.UserId).Distinct(StringComparer.Ordinal).ToArray();
        var history = await db.ProfileChangeRequests.AsNoTracking()
            .Where(x => userIds.Contains(x.UserId))
            .Select(x => new { x.Id, x.UserId, x.Status, x.CreatedAtUtc })
            .OrderBy(x => x.CreatedAtUtc).ThenBy(x => x.Id)
            .ToListAsync(ct);

        var totalByUser = history.GroupBy(x => x.UserId).ToDictionary(g => g.Key, g => g.Count());
        var approvedByUser = history.GroupBy(x => x.UserId).ToDictionary(g => g.Key, g => g.Count(r => r.Status == ChangeStatus.Approved));
        var approvedRank = new Dictionary<int, int>();
        foreach (var group in history.GroupBy(x => x.UserId))
        {
            var rank = 0;
            foreach (var row in group)
            {
                if (row.Status == ChangeStatus.Approved)
                {
                    rank++;
                    approvedRank[row.Id] = rank;
                }
            }
        }

        return items.Select(x =>
        {
            var approvedCount = approvedByUser.GetValueOrDefault(x.UserId);
            var totalCount = totalByUser.GetValueOrDefault(x.UserId);
            var changeNumber = x.Status == ChangeStatus.Approved
                ? approvedRank.GetValueOrDefault(x.Id, 1)
                : approvedCount + 1;
            return new ProfileChangeItemDto(
                x.Id,
                x.UserId,
                x.User?.Email ?? string.Empty,
                x.PreviousFullName,
                x.PreviousStudentCode,
                x.PreviousSpecializationId,
                x.PreviousSpecialization?.Name,
                x.RequestedFullName,
                x.RequestedStudentCode,
                x.RequestedSpecializationId,
                x.RequestedSpecialization?.Name,
                x.Status.ToString(),
                x.ReviewedById,
                x.ReviewedBy?.FullName,
                x.RejectionReason,
                x.CreatedAtUtc,
                x.ReviewedAtUtc,
                changeNumber,
                approvedCount,
                totalCount);
        }).ToArray();
    }
}
