using CourseHub.BLL.Abstractions.Repositories;
using CourseHub.BLL.DTOs.Common;
using CourseHub.Domain.Entities;
using CourseHub.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace CourseHub.DAL.Repositories;

public class Repository<T>(AppDbContext db) : IRepository<T> where T : class
{
    protected readonly AppDbContext Db = db;
    protected DbSet<T> Set => Db.Set<T>();
    public async Task<T?> GetByIdAsync(int id, CancellationToken ct) => await Set.FindAsync([id], ct);
    public async Task AddAsync(T entity, CancellationToken ct) => await Set.AddAsync(entity, ct);
    public void Update(T entity) => Set.Update(entity);
    public void Remove(T entity) => Set.Remove(entity);
}

public sealed class SpecializationRepository(AppDbContext db) : Repository<Specialization>(db), ISpecializationRepository
{
    public async Task<IReadOnlyList<Specialization>> ListAsync(bool includeInactive, CancellationToken ct) =>
        await Db.Specializations.AsNoTracking().Where(x => includeInactive || x.IsActive).OrderBy(x => x.Name).ToListAsync(ct);
    public Task<bool> CodeExistsAsync(string code, int? excludeId, CancellationToken ct) =>
        Db.Specializations.AnyAsync(x => x.Code == code && (!excludeId.HasValue || x.Id != excludeId), ct);
    public Task<bool> IsActiveAsync(int id, CancellationToken ct) => Db.Specializations.AnyAsync(x => x.Id == id && x.IsActive, ct);
    public Task<bool> IsInUseAsync(int id, CancellationToken ct) =>
        Db.Users.AnyAsync(x => x.SpecializationId == id, ct).ContinueWith(async usersTask => usersTask.Result || await Db.SubjectSpecializations.AnyAsync(x => x.SpecializationId == id, ct), ct).Unwrap();
}

public sealed class SubjectRepository(AppDbContext db) : Repository<Subject>(db), ISubjectRepository
{
    public async Task<Subject?> GetWithSpecializationsAsync(int id, bool track, CancellationToken ct)
    {
        var query = Db.Subjects.Include(x => x.SubjectSpecializations).ThenInclude(x => x.Specialization).AsQueryable();
        if (!track) query = query.AsNoTracking();
        return await query.FirstOrDefaultAsync(x => x.Id == id, ct);
    }
    public async Task<IReadOnlyList<Subject>> ListAsync(SubjectFilter filter, CancellationToken ct)
    {
        var query = Db.Subjects.AsNoTracking().Include(x => x.SubjectSpecializations).ThenInclude(x => x.Specialization).AsQueryable();
        if (!filter.IncludeInactive) query = query.Where(x => x.IsActive);
        if (filter.Level.HasValue || filter.Semester.HasValue || filter.SpecializationId.HasValue)
            query = query.Where(s => s.SubjectSpecializations.Any(link =>
                (!filter.Level.HasValue || link.Level == filter.Level) &&
                (!filter.Semester.HasValue || link.Semester == filter.Semester) &&
                (!filter.SpecializationId.HasValue || link.SpecializationId == filter.SpecializationId)));
        return await query.OrderBy(x => x.Code).ToListAsync(ct);
    }
    public Task<bool> CodeExistsAsync(string code, int? excludeId, CancellationToken ct) =>
        Db.Subjects.AnyAsync(x => x.Code == code && (!excludeId.HasValue || x.Id != excludeId), ct);
    public Task<bool> HasResourcesAsync(int id, CancellationToken ct) => Db.Resources.AnyAsync(x => x.SubjectId == id, ct);
    public Task<bool> HasLevelAsync(int id, byte level, CancellationToken ct) => Db.Subjects.AnyAsync(x => x.Id == id && x.SubjectSpecializations.Any(link => link.Level == level), ct);
}

public sealed class ResourceRepository(AppDbContext db) : Repository<Resource>(db), IResourceRepository
{
    public Task<bool> TitleExistsAsync(int subjectId, string title, CancellationToken ct, int? excludeId = null) =>
        Db.Resources.AnyAsync(x => x.SubjectId == subjectId && EF.Property<string>(x, "NormalizedTitle") == title.Trim().ToUpper()
            && (!excludeId.HasValue || x.Id != excludeId.Value), ct);
    public async Task DetachChildrenAsync(IReadOnlyCollection<int> parentIds, CancellationToken ct)
    {
        if (parentIds.Count == 0) return;
        var children = await Db.Resources.Where(x => x.ParentResourceId.HasValue && parentIds.Contains(x.ParentResourceId.Value)).ToListAsync(ct);
        foreach (var child in children) child.ParentResourceId = null;
    }
    public async Task<IReadOnlyList<Resource>> ListRelatedAsync(int parentId, CancellationToken ct) =>
        await Db.Resources.AsNoTracking().Include(x => x.Subject).Include(x => x.UploadedBy).Include(x => x.ApprovedBy)
            .Where(x => x.ParentResourceId == parentId).OrderByDescending(x => x.UploadedAt).ThenByDescending(x => x.Id).ToListAsync(ct);
    public Task<Resource?> GetWithDetailsAsync(int id, CancellationToken ct) =>
        Db.Resources.AsNoTracking().Include(x => x.Subject).Include(x => x.UploadedBy).Include(x => x.ApprovedBy).FirstOrDefaultAsync(x => x.Id == id, ct);
    public Task<Resource?> GetTrackedAsync(int id, CancellationToken ct) => Db.Resources.Include(x => x.Subject).FirstOrDefaultAsync(x => x.Id == id, ct);
    public async Task<IReadOnlyList<Resource>> ListByUploaderAsync(string userId, CancellationToken ct) =>
        await Db.Resources.Where(x => x.UploadedById == userId).ToListAsync(ct);
    public async Task<IReadOnlyList<Resource>> ListByUploaderWithDetailsAsync(string userId, CancellationToken ct) =>
        await Db.Resources.AsNoTracking().Include(x => x.Subject).Include(x => x.UploadedBy).Include(x => x.ApprovedBy)
            .Where(x => x.UploadedById == userId && x.Subject.IsActive).OrderByDescending(x => x.UploadedAt).ToListAsync(ct);
    public async Task<PagedResult<Resource>> SearchAsync(ResourceSearchCriteria c, CancellationToken ct)
    {
        var query = Db.Resources.AsNoTracking().Include(x => x.Subject).Include(x => x.UploadedBy).Include(x => x.ApprovedBy).AsQueryable();
        if (!c.IncludeInactiveSubjects) query = query.Where(x => x.Subject.IsActive);
        if (c.SubjectId.HasValue) query = query.Where(x => x.SubjectId == c.SubjectId.Value);
        if (!string.IsNullOrWhiteSpace(c.Category)) query = query.Where(x => x.Category == c.Category);
        if (!string.IsNullOrWhiteSpace(c.Query))
        {
            var escaped = c.Query.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_").Replace("[", "\\[");
            query = query.Where(x => EF.Functions.Like(x.Title, $"%{escaped}%", "\\"));
        }
        var count = await query.CountAsync(ct);
        query = c.Order == SortOrder.Desc
            ? query.OrderByDescending(x => x.UploadedAt).ThenByDescending(x => x.Id)
            : query.OrderBy(x => x.UploadedAt).ThenBy(x => x.Id);
        var items = await query.Skip((c.Page - 1) * c.PageSize).Take(c.PageSize).ToListAsync(ct);
        return new PagedResult<Resource>(items, c.Page, c.PageSize, count, (int)Math.Ceiling(count / (double)c.PageSize), count == 0 && !string.IsNullOrWhiteSpace(c.Query) ? "No resources match your search." : null);
    }
    public Task<bool> HashExistsAsync(int subjectId, string hash, CancellationToken ct, int? excludeResourceId = null) =>
        Db.Resources.AnyAsync(x => x.SubjectId == subjectId && x.ContentHash == hash && (!excludeResourceId.HasValue || x.Id != excludeResourceId), ct);
    public async Task<long> SumFileSizesByUploaderAsync(string userId, CancellationToken ct) =>
        await Db.Resources.AsNoTracking().Where(x => x.UploadedById == userId)
            .SumAsync(x => (long?)x.FileSize, ct) ?? 0L;
}

public sealed class UserRepository(AppDbContext db) : IUserRepository
{
    private readonly AppDbContext Db = db;
    public Task<bool> StudentCodeExistsAsync(string code, CancellationToken ct) => Db.Users.AnyAsync(x => x.StudentCode == code, ct);
    public Task<ApplicationUser?> FindByStudentCodeAsync(string code, CancellationToken ct) => Db.Users.Include(x => x.Specialization).FirstOrDefaultAsync(x => x.StudentCode == code, ct);
    public async Task<IReadOnlyList<ApplicationUser>> ListStudentsAsync(short? enrollmentYear, CancellationToken ct)
    {
        var studentRoleIds = await Db.Roles.Where(x => x.NormalizedName == "STUDENT" || x.NormalizedName == "GRADUATED").Select(x => x.Id).ToListAsync(ct);
        if (studentRoleIds.Count == 0) return [];
        var query = Db.Users.AsNoTracking().Include(x => x.Specialization)
            .Where(x => x.EmailConfirmed && Db.UserRoles.Any(role => role.UserId == x.Id && studentRoleIds.Contains(role.RoleId)));
        if (enrollmentYear.HasValue) query = query.Where(x => x.EnrollmentYear == enrollmentYear.Value);
        return await query.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).ToListAsync(ct);
    }
    public async Task<IReadOnlyList<ApplicationUser>> ListUnverifiedStudentAccountsAsync(CancellationToken ct) =>
        await Db.Users.AsNoTracking()
            .Where(user => !user.EmailConfirmed && user.StudentCode != null)
            .OrderByDescending(user => user.CreatedAt)
            .Take(500)
            .ToListAsync(ct);
    public async Task<IReadOnlyDictionary<string, int>> GetUploadCountsAsync(IReadOnlyCollection<string> userIds, CancellationToken ct)
    {
        if (userIds.Count == 0) return new Dictionary<string, int>();
        return await Db.Resources.AsNoTracking().Where(x => userIds.Contains(x.UploadedById))
            .GroupBy(x => x.UploadedById).Select(x => new { UserId = x.Key, Count = x.Count() })
            .ToDictionaryAsync(x => x.UserId, x => x.Count, ct);
    }
    public async Task<IReadOnlyDictionary<string, string>> GetPublicAdminBadgesAsync(IReadOnlyCollection<string> userIds, CancellationToken ct)
    {
        if (userIds.Count == 0) return new Dictionary<string, string>();
        var roles = await Db.UserRoles.AsNoTracking()
            .Where(link => userIds.Contains(link.UserId))
            .Join(Db.Roles.AsNoTracking(), link => link.RoleId, role => role.Id, (link, role) => new { link.UserId, role.NormalizedName })
            .Where(row => row.NormalizedName == "ADMIN" || row.NormalizedName == "COHORTADMIN")
            .ToListAsync(ct);
        return roles.GroupBy(row => row.UserId).ToDictionary(
            group => group.Key,
            group => group.Any(row => row.NormalizedName == "ADMIN") ? "SuperAdmin" : "CohortAdmin");
    }
    public Task<int> CountUploadedResourcesAsync(string userId, CancellationToken ct) =>
        Db.Resources.CountAsync(x => x.UploadedById == userId, ct);
    public Task<ApplicationUser?> GetWithSpecializationAsync(string userId, CancellationToken ct) => Db.Users.AsNoTracking().Include(x => x.Specialization).FirstOrDefaultAsync(x => x.Id == userId, ct);
    public Task<RefreshToken?> FindRefreshTokenByHashAsync(string hash, CancellationToken ct) =>
        Db.RefreshTokens.AsNoTracking().Include(token => token.User)
            .FirstOrDefaultAsync(token => token.TokenHash == hash || token.PreviousTokenHash == hash, ct);
    public async Task StoreRefreshTokenAsync(RefreshToken refreshToken, CancellationToken ct)
    {
        await Db.RefreshTokens.AddAsync(refreshToken, ct);
        await Db.SaveChangesAsync(ct);
    }
    public async Task<bool> TryRotateRefreshTokenAsync(Guid sessionId, string expectedCurrentHash, RefreshToken replacement, CancellationToken ct)
    {
        var updated = await Db.RefreshTokens.Where(token => token.Id == sessionId && token.TokenHash == expectedCurrentHash)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(token => token.TokenHash, replacement.TokenHash)
                .SetProperty(token => token.PreviousTokenHash, replacement.PreviousTokenHash)
                .SetProperty(token => token.PreviousTokenGraceExpiresAtTicks, replacement.PreviousTokenGraceExpiresAtTicks)
                .SetProperty(token => token.ExpiresAtTicks, replacement.ExpiresAtTicks)
                .SetProperty(token => token.IsPersistent, replacement.IsPersistent)
                .SetProperty(token => token.ProtectedCurrentToken, replacement.ProtectedCurrentToken), ct);
        return updated == 1;
    }
    public async Task RemoveRefreshTokenAsync(Guid sessionId, CancellationToken ct)
    {
        var refreshToken = await Db.RefreshTokens.FindAsync([sessionId], ct);
        if (refreshToken is null) return;
        Db.RefreshTokens.Remove(refreshToken);
        await Db.SaveChangesAsync(ct);
    }
    public Task RemoveAllRefreshTokensAsync(string userId, CancellationToken ct) =>
        Db.RefreshTokens.Where(token => token.UserId == userId).ExecuteDeleteAsync(ct);
    public Task<bool> IsIpBannedAsync(string ipAddress, CancellationToken ct) =>
        Db.Users.AsNoTracking().AnyAsync(x => x.IsIpBanned && x.LastKnownIpAddress == ipAddress, ct);
    public Task<bool> IsEmailBlacklistedAsync(string normalizedEmail, CancellationToken ct) =>
        Db.BlacklistedEmails.AsNoTracking().AnyAsync(x => x.NormalizedEmail == normalizedEmail, ct);
    public async Task AddBlacklistedEmailAsync(string normalizedEmail, DateTime blacklistedAtUtc, CancellationToken ct)
    {
        if (await IsEmailBlacklistedAsync(normalizedEmail, ct)) return;
        await Db.BlacklistedEmails.AddAsync(new BlacklistedEmail
        {
            NormalizedEmail = normalizedEmail,
            BlacklistedAtUtc = blacklistedAtUtc
        }, ct);
    }
    public async Task<IReadOnlyList<BlacklistedEmail>> ListBlacklistedEmailsAsync(CancellationToken ct) =>
        await Db.BlacklistedEmails.AsNoTracking()
            .OrderByDescending(email => email.BlacklistedAtUtc)
            .Take(500)
            .ToListAsync(ct);
    public async Task RemoveBlacklistedEmailAsync(string normalizedEmail, CancellationToken ct) =>
        await Db.BlacklistedEmails.Where(email => email.NormalizedEmail == normalizedEmail).ExecuteDeleteAsync(ct);
}

public sealed class PendingRegistrationRepository(AppDbContext db) : IPendingRegistrationRepository
{
    public Task<PendingRegistration?> FindByEmailAsync(string email, CancellationToken ct) =>
        db.PendingRegistrations.SingleOrDefaultAsync(x => x.Email == email, ct);

    public Task<bool> StudentCodeExistsAsync(string studentCode, string? exceptEmail, CancellationToken ct) =>
        db.PendingRegistrations.AnyAsync(x => x.StudentCode == studentCode && x.Email != exceptEmail, ct);

    public Task AddAsync(PendingRegistration registration, CancellationToken ct) =>
        db.PendingRegistrations.AddAsync(registration, ct).AsTask();

    public void Remove(PendingRegistration registration) => db.PendingRegistrations.Remove(registration);

    public async Task RemoveExpiredAsync(DateTime nowUtc, CancellationToken ct) =>
        // Keep the registration details after an OTP expires so the user can request
        // a fresh code from the recovery link. Discard abandoned registrations after
        // seven days instead of deleting them when the ten-minute code expires.
        await db.PendingRegistrations.Where(x => x.CreatedAtUtc <= nowUtc.AddDays(-7)).ExecuteDeleteAsync(ct);
}

public sealed class FileTypeRepository(AppDbContext db) : Repository<FileType>(db), IFileTypeRepository
{
    public async Task<IReadOnlyList<FileType>> ListAsync(CancellationToken ct) =>
        await Db.FileTypes.AsNoTracking().OrderBy(x => x.SortOrder).ThenBy(x => x.Label).ToListAsync(ct);

    public Task<FileType?> FindByCodeAsync(string code, CancellationToken ct) =>
        Db.FileTypes.AsNoTracking().FirstOrDefaultAsync(x => x.Code == code, ct);

    public Task<bool> CodeExistsAsync(string code, int? excludeId, CancellationToken ct) =>
        Db.FileTypes.AnyAsync(x => x.Code == code && (!excludeId.HasValue || x.Id != excludeId), ct);

    public async Task<bool> IsInUseAsync(string code, CancellationToken ct) =>
        await Db.Resources.AnyAsync(x => x.Category == code, ct)
        || await Db.ResourceChangeRequests.AnyAsync(x => x.Category == code &&
            (x.Status == ChangeStatus.Pending || x.Status == ChangeStatus.Processing), ct);
}



