using CourseHub.Domain.Entities;
using CourseHub.Domain.Enums;
using CourseHub.BLL.DTOs.Common;

namespace CourseHub.BLL.Abstractions.Repositories;

public interface IRepository<T> where T : class
{
    Task<T?> GetByIdAsync(int id, CancellationToken ct);
    Task AddAsync(T entity, CancellationToken ct);
    void Update(T entity);
    void Remove(T entity);
}

public sealed record SubjectFilter(byte? Level = null, byte? Semester = null, int? SpecializationId = null, bool IncludeInactive = false);
public sealed record ResourceSearchCriteria(string? Query, int? SubjectId, string? Category, SortOrder Order, int Page, int PageSize, bool IncludeInactiveSubjects = false);

public interface ISpecializationRepository : IRepository<Specialization>
{
    Task<IReadOnlyList<Specialization>> ListAsync(bool includeInactive, CancellationToken ct);
    Task<bool> CodeExistsAsync(string code, int? excludeId, CancellationToken ct);
    Task<bool> IsActiveAsync(int id, CancellationToken ct);
    Task<bool> IsInUseAsync(int id, CancellationToken ct);
}
public interface ISubjectRepository : IRepository<Subject>
{
    Task<Subject?> GetWithSpecializationsAsync(int id, bool track, CancellationToken ct);
    Task<IReadOnlyList<Subject>> ListAsync(SubjectFilter filter, CancellationToken ct);
    Task<bool> CodeExistsAsync(string code, int? excludeId, CancellationToken ct);
    Task<bool> HasResourcesAsync(int id, CancellationToken ct);
    Task<bool> HasLevelAsync(int id, byte level, CancellationToken ct);
}
public interface IResourceRepository : IRepository<Resource>
{
    Task<bool> TitleExistsAsync(int subjectId, string title, CancellationToken ct, int? excludeId = null);
    Task DetachChildrenAsync(IReadOnlyCollection<int> parentIds, CancellationToken ct);
    Task<IReadOnlyList<Resource>> ListRelatedAsync(int parentId, CancellationToken ct);
    Task<Resource?> GetWithDetailsAsync(int id, CancellationToken ct);
    Task<Resource?> GetTrackedAsync(int id, CancellationToken ct);
    Task<IReadOnlyList<Resource>> ListByUploaderAsync(string userId, CancellationToken ct);
    Task<IReadOnlyList<Resource>> ListByUploaderWithDetailsAsync(string userId, CancellationToken ct);
    Task<PagedResult<Resource>> SearchAsync(ResourceSearchCriteria criteria, CancellationToken ct);
    Task<bool> HashExistsAsync(int subjectId, string hash, CancellationToken ct, int? excludeResourceId = null);
    Task<long> SumFileSizesByUploaderAsync(string userId, CancellationToken ct);
}
public interface IUserRepository
{
    Task<bool> StudentCodeExistsAsync(string code, CancellationToken ct);
    Task<ApplicationUser?> FindByStudentCodeAsync(string code, CancellationToken ct);
    Task<IReadOnlyList<ApplicationUser>> ListStudentsAsync(short? enrollmentYear, CancellationToken ct);
    Task<IReadOnlyList<ApplicationUser>> ListUnverifiedStudentAccountsAsync(CancellationToken ct);
    Task<IReadOnlyDictionary<string, int>> GetUploadCountsAsync(IReadOnlyCollection<string> userIds, CancellationToken ct);
    Task<IReadOnlyDictionary<string, string>> GetPublicAdminBadgesAsync(IReadOnlyCollection<string> userIds, CancellationToken ct);
    Task<int> CountUploadedResourcesAsync(string userId, CancellationToken ct);
    Task<ApplicationUser?> GetWithSpecializationAsync(string userId, CancellationToken ct);
    Task<RefreshToken?> FindRefreshTokenByHashAsync(string hash, CancellationToken ct);
    Task StoreRefreshTokenAsync(RefreshToken refreshToken, CancellationToken ct);
    Task<bool> TryRotateRefreshTokenAsync(Guid sessionId, string expectedCurrentHash, RefreshToken replacement, CancellationToken ct);
    Task RemoveRefreshTokenAsync(Guid sessionId, CancellationToken ct);
    Task RemoveAllRefreshTokensAsync(string userId, CancellationToken ct);
    Task<bool> IsIpBannedAsync(string ipAddress, CancellationToken ct);
    Task<bool> IsEmailBlacklistedAsync(string normalizedEmail, CancellationToken ct);
    Task AddBlacklistedEmailAsync(string normalizedEmail, DateTime blacklistedAtUtc, CancellationToken ct);
    Task<IReadOnlyList<BlacklistedEmail>> ListBlacklistedEmailsAsync(CancellationToken ct);
    Task RemoveBlacklistedEmailAsync(string normalizedEmail, CancellationToken ct);
}

public interface IFileTypeRepository : IRepository<FileType>
{
    Task<IReadOnlyList<FileType>> ListAsync(CancellationToken ct);
    Task<FileType?> FindByCodeAsync(string code, CancellationToken ct);
    Task<bool> CodeExistsAsync(string code, int? excludeId, CancellationToken ct);
    Task<bool> IsInUseAsync(string code, CancellationToken ct);
}
public interface IPendingRegistrationRepository
{
    Task<PendingRegistration?> FindByEmailAsync(string email, CancellationToken ct);
    Task<bool> StudentCodeExistsAsync(string studentCode, string? exceptEmail, CancellationToken ct);
    Task AddAsync(PendingRegistration registration, CancellationToken ct);
    void Remove(PendingRegistration registration);
    Task RemoveExpiredAsync(DateTime nowUtc, CancellationToken ct);
}

public interface IUnitOfWork
{
    ISpecializationRepository Specializations { get; }
    ISubjectRepository Subjects { get; }
    IResourceRepository Resources { get; }
    IUserRepository Users { get; }
    IPendingRegistrationRepository PendingRegistrations { get; }
    IFileTypeRepository FileTypes { get; }
    Task<int> SaveChangesAsync(CancellationToken ct);
    Task<IUnitOfWorkTransaction> BeginTransactionAsync(CancellationToken ct);
}

public interface IUnitOfWorkTransaction : IAsyncDisposable
{
    Task CommitAsync(CancellationToken ct);
}


