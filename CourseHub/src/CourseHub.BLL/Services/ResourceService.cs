using System.Security.Cryptography;
using CourseHub.BLL.Abstractions;
using CourseHub.BLL.Abstractions.Repositories;
using CourseHub.BLL.DTOs.Common;
using CourseHub.BLL.DTOs.Resources;
using CourseHub.BLL.Results;
using CourseHub.Domain.Constants;
using CourseHub.Domain.Entities;
using CourseHub.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace CourseHub.BLL.Services;

public sealed class ResourceService(IUnitOfWork work, IFileStorage storage, ICurrentUser currentUser, TimeProvider timeProvider, ILogger<ResourceService> logger) : IResourceService
{
    private const string PdfContentType = "application/pdf";
    private const string DownloadContentType = "application/octet-stream";

    public async Task<Result<PagedResult<ResourceDto>>> ListBySubjectAsync(int subjectId, string? order, int page, int pageSize, bool isAdmin, CancellationToken ct)
    {
        var subject = await work.Subjects.GetByIdAsync(subjectId, ct);
        if (subject is null || (!subject.IsActive && !isAdmin)) return Error.NotFound(ErrorCodes.SubjectNotFound, "The subject was not found.");
        return await SearchAsync(null, order, subjectId, null, page, pageSize, isAdmin, ct);
    }

    public async Task<Result<PagedResult<ResourceDto>>> SearchAsync(string? query, string? order, int? subjectId, ResourceCategory? category, int page, int pageSize, bool isAdmin, CancellationToken ct)
    {
        if (!Enum.TryParse<SortOrder>(order ?? "desc", true, out var sort))
            return new Error(ErrorCodes.InvalidSortOrder, "Order must be 'asc' or 'desc'.", ErrorType.Validation);
        page = Math.Max(page, 1); pageSize = Math.Clamp(pageSize, 1, Limits.MaxPageSize);
        var rows = await work.Resources.SearchAsync(new ResourceSearchCriteria(query, subjectId, category, sort, page, pageSize, isAdmin), ct);
        return new PagedResult<ResourceDto>(rows.Items.Select(Map).ToArray(), rows.Page, rows.PageSize, rows.TotalCount, rows.TotalPages, rows.Message);
    }

    public async Task<Result<ResourceDto>> GetAsync(int id, bool isAdmin, CancellationToken ct)
    {
        var resource = await work.Resources.GetWithDetailsAsync(id, ct);
        if (resource is null || (!resource.Subject.IsActive && !isAdmin)) return Error.NotFound(ErrorCodes.ResourceNotFound, "The resource was not found.");
        return Map(resource);
    }

    public async Task<Result<ResourceDto>> UploadAsync(ResourceUpload request, CancellationToken ct)
    {
        var errors = new Dictionary<string, string[]>();
        if (!currentUser.IsAuthenticated || string.IsNullOrWhiteSpace(currentUser.UserId)) return Error.Unauthorized();
        if (!string.Equals(currentUser.Role, Roles.Student, StringComparison.Ordinal)
            && !string.Equals(currentUser.Role, Roles.Admin, StringComparison.Ordinal)
            && !currentUser.IsCohortAdmin) return Error.Forbidden();
        if (string.IsNullOrWhiteSpace(request.Title) || request.Title.Trim().Length > 200) errors["title"] = ["Title is required and must not exceed 200 characters."];
        if (request.Description?.Length > 1000) errors["description"] = ["Description must not exceed 1000 characters."];
        if (!Enum.IsDefined(request.Category)) errors["category"] = ["Category is invalid."];
        if (request.Length <= 0) return new Error(ErrorCodes.FileRequired, "A non-empty PDF or HTML file is required.", ErrorType.Validation);
        if (request.Length > Limits.MaxFileSizeBytes) return new Error(ErrorCodes.FileTooLarge, "The file exceeds the 5 MiB limit.", ErrorType.PayloadTooLarge);
        var extension = Path.GetExtension(request.FileName);
        var isPdf = string.Equals(extension, ".pdf", StringComparison.OrdinalIgnoreCase);
        var isHtml = string.Equals(extension, ".html", StringComparison.OrdinalIgnoreCase)
            || string.Equals(extension, ".htm", StringComparison.OrdinalIgnoreCase);
        if ((!isPdf && !isHtml) || (isPdf && !string.Equals(request.ContentType, PdfContentType, StringComparison.OrdinalIgnoreCase)))
            return new Error(ErrorCodes.UnsupportedFileType, "Only PDF and HTML files are supported.", ErrorType.UnsupportedMediaType);
        if (errors.Count > 0) return Error.Validation(errors);
        var subject = await work.Subjects.GetByIdAsync(request.SubjectId, ct);
        if (subject is null || !subject.IsActive) return Error.NotFound(ErrorCodes.SubjectNotFound, "The subject was not found.");
        if (currentUser.IsCohortAdmin && (!currentUser.SuggestedLevel.HasValue || !await work.Subjects.HasLevelAsync(request.SubjectId, currentUser.SuggestedLevel.Value, ct))) return Error.Forbidden();

        await using var buffer = new MemoryStream((int)Math.Min(request.Length, int.MaxValue));
        await request.Content.CopyToAsync(buffer, ct);
        var bytes = buffer.ToArray();
        if (bytes.Length > Limits.MaxFileSizeBytes) return new Error(ErrorCodes.FileTooLarge, "The file exceeds the 5 MiB limit.", ErrorType.PayloadTooLarge);
        if (isPdf && (bytes.Length < 5 || !bytes.AsSpan(0, 5).SequenceEqual("%PDF-"u8)))
            return new Error(ErrorCodes.InvalidPdfSignature, "The file does not have a valid PDF signature.", ErrorType.UnsupportedMediaType);
        var hash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        if (await work.Resources.HashExistsAsync(request.SubjectId, hash, ct)) return Error.Conflict(ErrorCodes.DuplicateResource, "A resource with the same content already exists in this subject.");

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var relative = $"{now:yyyy}/{now:MM}/{Guid.NewGuid():N}{(isPdf ? ".pdf" : ".html")}";
        var safeName = SanitizeFileName(request.FileName);
        await using var stream = new MemoryStream(bytes, writable: false);
        await storage.SaveAsync(stream, relative, ct);
        var resource = new Resource
        {
            Title = request.Title.Trim(), Description = request.Description?.Trim(), Category = request.Category,
            AcademicYear = request.AcademicYear, OriginalFileName = safeName, StoredFileName = relative,
            ContentType = isPdf ? PdfContentType : DownloadContentType, FileSize = bytes.LongLength, ContentHash = hash, UploadedAt = now,
            UploadedById = currentUser.UserId, SubjectId = request.SubjectId
        };
        try
        {
            await work.Resources.AddAsync(resource, ct);
            await work.SaveChangesAsync(ct);
        }
        catch (UniqueConstraintViolationException)
        {
            await storage.DeleteAsync(relative, ct);
            return Error.Conflict(ErrorCodes.DuplicateResource, "A resource with the same content already exists in this subject.");
        }
        catch
        {
            await storage.DeleteAsync(relative, ct);
            throw;
        }
        var details = await work.Resources.GetWithDetailsAsync(resource.Id, ct);
        logger.LogInformation("Resource {ResourceId} uploaded by {UserId}, {FileSize} bytes", resource.Id, currentUser.UserId, resource.FileSize);
        return Map(details ?? resource);
    }

    public async Task<Result<ResourceDownload>> DownloadAsync(int id, bool isAdmin, CancellationToken ct)
    {
        var resource = await work.Resources.GetWithDetailsAsync(id, ct);
        if (resource is null || (!resource.Subject.IsActive && !isAdmin)) return Error.NotFound(ErrorCodes.ResourceNotFound, "The resource was not found.");
        if (!await storage.ExistsAsync(resource.StoredFileName, ct))
        {
            logger.LogError("Stored file for resource {ResourceId} is missing", id);
            return Error.NotFound(ErrorCodes.FileMissing, "The stored file is missing.");
        }
        return new ResourceDownload(await storage.OpenReadAsync(resource.StoredFileName, ct), resource.OriginalFileName, PdfContentType);
    }

    public async Task<Result> DeleteAsync(int id, CancellationToken ct)
    {
        var resource = await work.Resources.GetByIdAsync(id, ct);
        if (resource is null) return Error.NotFound(ErrorCodes.ResourceNotFound, "The resource was not found.");
        if (currentUser.IsCohortAdmin && (!currentUser.SuggestedLevel.HasValue || !await work.Subjects.HasLevelAsync(resource.SubjectId, currentUser.SuggestedLevel.Value, ct))) return Error.Forbidden();
        var stored = resource.StoredFileName;
        work.Resources.Remove(resource);
        await work.SaveChangesAsync(ct);
        try { await storage.DeleteAsync(stored, ct); }
        catch (Exception ex) { logger.LogWarning(ex, "Could not remove stored file for deleted resource {ResourceId}", id); }
        return Result.Success();
    }

    private static string SanitizeFileName(string fileName)
    {
        var name = Path.GetFileName(fileName).Replace('/', ' ').Replace('\\', ' ').Trim();
        name = new string(name.Where(ch => !char.IsControl(ch)).Take(255).ToArray());
        return string.IsNullOrWhiteSpace(name) ? "resource.pdf" : name;
    }

    private static ResourceDto Map(Resource r) => new(r.Id, r.Title, r.Description, r.Category, r.AcademicYear, r.OriginalFileName, r.FileSize, r.UploadedAt,
        new ResourceUploaderDto(r.UploadedBy?.Id ?? r.UploadedById, r.UploadedBy?.FullName ?? string.Empty),
        new ResourceSubjectDto(r.Subject?.Id ?? r.SubjectId, r.Subject?.Code ?? string.Empty, r.Subject?.Name ?? string.Empty));
}

