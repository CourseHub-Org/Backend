using CourseHub.BLL.Abstractions.Repositories;
using CourseHub.BLL.Results;
using CourseHub.DAL.Repositories;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace CourseHub.DAL;

public sealed class UnitOfWork(AppDbContext db, SpecializationRepository specializations, SubjectRepository subjects, ResourceRepository resources, UserRepository users, PendingRegistrationRepository pendingRegistrations, FileTypeRepository fileTypes) : IUnitOfWork
{
    public ISpecializationRepository Specializations => specializations;
    public ISubjectRepository Subjects => subjects;
    public IResourceRepository Resources => resources;
    public IUserRepository Users => users;
    public IPendingRegistrationRepository PendingRegistrations => pendingRegistrations;
    public IFileTypeRepository FileTypes => fileTypes;
    public async Task<IUnitOfWorkTransaction> BeginTransactionAsync(CancellationToken ct) =>
        new UnitOfWorkTransaction(await db.Database.BeginTransactionAsync(ct));

    public async Task<int> SaveChangesAsync(CancellationToken ct)
    {
        try { return await db.SaveChangesAsync(ct); }
        catch (DbUpdateException ex) when (FindSqlException(ex) is { Number: 2601 or 2627 } sql)
        {
            var index = sql.Message.Contains("IX_Subjects_Code", StringComparison.OrdinalIgnoreCase) ? "IX_Subjects_Code"
                : sql.Message.Contains("IX_Specializations_Code", StringComparison.OrdinalIgnoreCase) ? "IX_Specializations_Code"
                : sql.Message.Contains("IX_Resources_SubjectId_ContentHash", StringComparison.OrdinalIgnoreCase) ? "IX_Resources_SubjectId_ContentHash"
                : sql.Message.Contains("IX_FileTypes_Code", StringComparison.OrdinalIgnoreCase) ? "IX_FileTypes_Code" : "unique_constraint";
            if (sql.Message.Contains("IX_Resources_SubjectId_NormalizedTitle", StringComparison.OrdinalIgnoreCase)) index = "IX_Resources_SubjectId_NormalizedTitle";
            throw new UniqueConstraintViolationException(index);
        }
        catch (DbUpdateException ex) when (FindSqlException(ex) is { Number: 51001 })
        {
            throw new UploadQuotaExceededException();
        }
    }

    private static SqlException? FindSqlException(Exception ex)
    {
        for (Exception? current = ex; current is not null; current = current.InnerException)
            if (current is SqlException sql) return sql;
        return null;
    }

    private sealed class UnitOfWorkTransaction(Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction transaction) : IUnitOfWorkTransaction
    {
        public Task CommitAsync(CancellationToken ct) => transaction.CommitAsync(ct);
        public ValueTask DisposeAsync() => transaction.DisposeAsync();
    }
}

