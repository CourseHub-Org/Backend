using System.Text.RegularExpressions;
using CourseHub.BLL.Abstractions;
using CourseHub.BLL.Abstractions.Repositories;
using CourseHub.BLL.DTOs.Catalog;
using CourseHub.BLL.Results;
using CourseHub.Domain.Entities;

namespace CourseHub.BLL.Services;

public sealed class FileTypeService(IUnitOfWork work) : IFileTypeService
{
    private static readonly Regex CodePattern = new("^[A-Za-z][A-Za-z0-9]{1,29}$", RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public async Task<Result<IReadOnlyList<FileTypeDto>>> ListAsync(CancellationToken ct) =>
        (await work.FileTypes.ListAsync(ct)).Select(Map).ToArray();

    public async Task<Result<FileTypeDto>> CreateAsync(FileTypeRequest request, CancellationToken ct)
    {
        var invalid = Validate(request, requireCode: true);
        if (invalid is not null) return invalid;
        var code = request.Code.Trim();
        if (await work.FileTypes.CodeExistsAsync(code, null, ct))
            return Error.Conflict(ErrorCodes.FileTypeCodeTaken, "A file type with this code already exists.");
        var entity = new FileType
        {
            Code = code,
            Label = request.Label.Trim(),
            SortOrder = request.SortOrder,
            IsActive = request.IsActive,
            IsAdminOnly = request.IsAdminOnly
        };
        await work.FileTypes.AddAsync(entity, ct);
        try { await work.SaveChangesAsync(ct); }
        catch (UniqueConstraintViolationException) { return Error.Conflict(ErrorCodes.FileTypeCodeTaken, "A file type with this code already exists."); }
        return Map(entity);
    }

    public async Task<Result<FileTypeDto>> UpdateAsync(int id, FileTypeRequest request, CancellationToken ct)
    {
        var invalid = Validate(request, requireCode: false);
        if (invalid is not null) return invalid;
        var entity = await work.FileTypes.GetByIdAsync(id, ct);
        if (entity is null) return Error.NotFound(ErrorCodes.FileTypeNotFound, "The file type was not found.");
        entity.Label = request.Label.Trim();
        entity.SortOrder = request.SortOrder;
        entity.IsActive = request.IsActive;
        entity.IsAdminOnly = request.IsAdminOnly;
        await work.SaveChangesAsync(ct);
        return Map(entity);
    }

    public async Task<Result> DeleteAsync(int id, CancellationToken ct)
    {
        var entity = await work.FileTypes.GetByIdAsync(id, ct);
        if (entity is null) return Error.NotFound(ErrorCodes.FileTypeNotFound, "The file type was not found.");
        if (entity.IsBuiltIn) return Error.Conflict(ErrorCodes.FileTypeInUse, "Built-in file types can be renamed or hidden, but not deleted.");
        if (await work.FileTypes.IsInUseAsync(entity.Code, ct))
            return Error.Conflict(ErrorCodes.FileTypeInUse, "This file type is used by uploaded files. Hide it instead of deleting it.");
        work.FileTypes.Remove(entity);
        await work.SaveChangesAsync(ct);
        return Result.Success();
    }

    private static Error? Validate(FileTypeRequest request, bool requireCode)
    {
        var errors = new Dictionary<string, string[]>();
        if (requireCode && (string.IsNullOrWhiteSpace(request.Code) || !CodePattern.IsMatch(request.Code.Trim())))
            errors["code"] = ["Use 2 to 30 English letters or digits, starting with a letter."];
        if (string.IsNullOrWhiteSpace(request.Label) || request.Label.Trim().Length is < 2 or > 80)
            errors["label"] = ["The label must be between 2 and 80 characters."];
        if (request.SortOrder is < 0 or > 10000)
            errors["sortOrder"] = ["Sort order must be between 0 and 10000."];
        return errors.Count == 0 ? null : Error.Validation(errors);
    }

    private static FileTypeDto Map(FileType entity) =>
        new(entity.Id, entity.Code, entity.Label, entity.SortOrder, entity.IsActive, entity.IsBuiltIn, entity.IsAdminOnly);
}
