using System.Security.Cryptography;
using System.Text;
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
    public async Task<Result<IReadOnlyList<ResourceDto>>> ListRelatedAsync(int id, bool isAdmin, CancellationToken ct)
    {
        var parent = await work.Resources.GetWithDetailsAsync(id, ct);
        if (parent is null || (!parent.Subject.IsActive && !isAdmin)) return Error.NotFound(ErrorCodes.ResourceNotFound, "The resource was not found.");
        if (parent.ParentResourceId.HasValue) return Result<IReadOnlyList<ResourceDto>>.Success([]);
        var files = await work.Resources.ListRelatedAsync(id, ct);
        return Result<IReadOnlyList<ResourceDto>>.Success(files.Select(Map).ToArray());
    }

    private const string PdfContentType = "application/pdf";
    private const string DownloadContentType = "application/octet-stream";
    private static readonly IReadOnlyDictionary<string, (string ContentType, string Extension)> ImageTypes = new Dictionary<string, (string, string)>(StringComparer.OrdinalIgnoreCase)
    {
        [".jpg"] = ("image/jpeg", ".jpg"), [".jpeg"] = ("image/jpeg", ".jpg"),
        [".png"] = ("image/png", ".png"), [".webp"] = ("image/webp", ".webp")
    };

    public Task<Result<ResourceDto>> AddDriveLinkAsync(DriveLinkUpload request, CancellationToken ct) =>
        AddDriveLinkCoreAsync(request, currentUser.UserId, null, ct);

    public Task<Result<ResourceDto>> PublishDriveLinkAsync(DriveLinkUpload request, string authorId, string? approvedById, CancellationToken ct) =>
        currentUser.IsAdmin || currentUser.IsCohortAdmin
            ? AddDriveLinkCoreAsync(request, authorId, approvedById, ct)
            : Task.FromResult(Result<ResourceDto>.Failure(Error.Forbidden()));

    private async Task<Result<ResourceDto>> AddDriveLinkCoreAsync(DriveLinkUpload request, string? authorId, string? approvedById, CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || string.IsNullOrWhiteSpace(currentUser.UserId)) return Error.Unauthorized();
        if (currentUser.Role != Roles.Student && currentUser.Role != Roles.Admin && !currentUser.IsCohortAdmin) return Error.Forbidden();
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(request.Title) || request.Title.Trim().Length > Limits.MaxResourceTitleLength) errors["title"] = ["العنوان مطلوب ولازم ميعديش 50 حرف."];
        if (request.Description?.Length > 1000) errors["description"] = ["Description must not exceed 1000 characters."];
        if (!Enum.IsDefined(request.Category)) errors["category"] = ["Category is invalid."];
        if (request.AcademicYear is short year && !IsValidAcademicYear(year)) errors["academicYear"] = ["Academic year is invalid."];
        if (!Uri.TryCreate(request.Url?.Trim(), UriKind.Absolute, out var url) || url.Scheme != Uri.UriSchemeHttps
            || !string.Equals(url.Host, "drive.google.com", StringComparison.OrdinalIgnoreCase) || !url.IsDefaultPort
            || !string.IsNullOrEmpty(url.UserInfo) || url.AbsolutePath == "/" || url.AbsoluteUri.Length > 2048)
            errors["url"] = ["Enter a Google Drive link from drive.google.com."];
        if (errors.Count > 0) return Error.Validation(errors);
        var subject = await work.Subjects.GetByIdAsync(request.SubjectId, ct);
        if (subject is null || !subject.IsActive) return Error.NotFound(ErrorCodes.SubjectNotFound, "The subject was not found.");
        if (await work.Resources.TitleExistsAsync(request.SubjectId, request.Title, ct)) return DuplicateTitle();
        if (request.ParentResourceId is int parentId)
        {
            var parent = await work.Resources.GetWithDetailsAsync(parentId, ct);
            if (parent is null || !parent.Subject.IsActive) return Error.NotFound(ErrorCodes.ResourceNotFound, "The parent resource was not found.");
            if (parent.ParentResourceId.HasValue) return Error.Validation(new Dictionary<string, string[]> { ["parentResourceId"] = ["Related files cannot have related files."] });
            if (parent.SubjectId != request.SubjectId) return Error.Validation(new Dictionary<string, string[]> { ["subjectId"] = ["Related files must use the parent resource's subject."] });
        }
        var link = url!.AbsoluteUri;
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("drive:" + link))).ToLowerInvariant();
        if (await work.Resources.HashExistsAsync(request.SubjectId, hash, ct)) return Error.Conflict(ErrorCodes.DuplicateResource, "This link already exists in this subject.");
        var resource = new Resource
        {
            Title = request.Title.Trim(), Description = request.Description?.Trim(), Category = request.Category,
            AcademicYear = request.AcademicYear, SubjectId = request.SubjectId, ParentResourceId = request.ParentResourceId,
            UploadedById = authorId!, ApprovedById = approvedById, UploadedAt = timeProvider.GetUtcNow().UtcDateTime,
            ExternalUrl = link, OriginalFileName = "Google Drive", StoredFileName = $"links/{Guid.NewGuid():N}",
            ContentType = "application/x-google-drive-link", FileSize = 0, ContentHash = hash
        };
        try
        {
            await work.Resources.AddAsync(resource, ct);
            await work.SaveChangesAsync(ct);
        }
        catch (UniqueConstraintViolationException ex) { return ex.IndexName == "IX_Resources_SubjectId_NormalizedTitle" ? DuplicateTitle() : Error.Conflict(ErrorCodes.DuplicateResource, "This link already exists in this subject."); }
        return Map(await work.Resources.GetWithDetailsAsync(resource.Id, ct) ?? resource);
    }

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

    public Task<Result<ResourceDto>> UploadAsync(ResourceUpload request, CancellationToken ct) =>
        UploadCoreAsync(request, currentUser.UserId, null, ct);

    public Task<Result<ResourceDto>> PublishUploadAsync(ResourceUpload request, string authorId, string? approvedById, CancellationToken ct) =>
        currentUser.IsAdmin || currentUser.IsCohortAdmin
            ? UploadCoreAsync(request, authorId, approvedById, ct)
            : Task.FromResult(Result<ResourceDto>.Failure(Error.Forbidden()));

    private async Task<Result<ResourceDto>> UploadCoreAsync(ResourceUpload request, string? authorId, string? approvedById, CancellationToken ct)
    {
        var errors = new Dictionary<string, string[]>();
        if (!currentUser.IsAuthenticated || string.IsNullOrWhiteSpace(currentUser.UserId)) return Error.Unauthorized();
        if (!string.Equals(currentUser.Role, Roles.Student, StringComparison.Ordinal)
            && !string.Equals(currentUser.Role, Roles.Admin, StringComparison.Ordinal)
            && !currentUser.IsCohortAdmin) return Error.Forbidden();
        if (string.IsNullOrWhiteSpace(request.Title) || request.Title.Trim().Length > Limits.MaxResourceTitleLength) errors["title"] = ["العنوان مطلوب ولازم ميعديش 50 حرف."];
        if (request.Description?.Length > 1000) errors["description"] = ["Description must not exceed 1000 characters."];
        if (!Enum.IsDefined(request.Category)) errors["category"] = ["Category is invalid."];
        if (request.AcademicYear is short uploadYear && !IsValidAcademicYear(uploadYear)) errors["academicYear"] = ["Enter a four-digit academic year between 2000 and next year."];
        if (request.Length <= 0) return new Error(ErrorCodes.FileRequired, "A non-empty PDF, HTML, or image file is required.", ErrorType.Validation);
        if (request.Length > Limits.MaxFileSizeBytes) return new Error(ErrorCodes.FileTooLarge, "The file exceeds the 3 MiB per-file limit.", ErrorType.PayloadTooLarge);
        var currentUploadBytes = await work.Resources.SumFileSizesByUploaderAsync(authorId!, ct);
        if (currentUploadBytes + request.Length > Limits.MaxUserUploadBytes)
            return QuotaExceeded();
        var extension = Path.GetExtension(request.FileName);
        var isPdf = string.Equals(extension, ".pdf", StringComparison.OrdinalIgnoreCase);
        var isHtml = string.Equals(extension, ".html", StringComparison.OrdinalIgnoreCase)
            || string.Equals(extension, ".htm", StringComparison.OrdinalIgnoreCase);
        var isImage = ImageTypes.TryGetValue(extension, out var imageType);
        if ((!isPdf && !isHtml && !isImage)
            || (isPdf && !string.Equals(request.ContentType, PdfContentType, StringComparison.OrdinalIgnoreCase))
            || (isImage && !string.Equals(request.ContentType, imageType.ContentType, StringComparison.OrdinalIgnoreCase)))
            return new Error(ErrorCodes.UnsupportedFileType, "Only PDF, HTML, JPG, PNG, and WEBP files are supported.", ErrorType.UnsupportedMediaType);
        if (errors.Count > 0) return Error.Validation(errors);
        var subject = await work.Subjects.GetByIdAsync(request.SubjectId, ct);
        if (subject is null || !subject.IsActive) return Error.NotFound(ErrorCodes.SubjectNotFound, "The subject was not found.");
        if (await work.Resources.TitleExistsAsync(request.SubjectId, request.Title, ct)) return DuplicateTitle();
        if (request.ParentResourceId is int parentId)
        {
            var parent = await work.Resources.GetWithDetailsAsync(parentId, ct);
            if (parent is null || !parent.Subject.IsActive) return Error.NotFound(ErrorCodes.ResourceNotFound, "The parent resource was not found.");
            if (parent.ParentResourceId.HasValue) return Error.Validation(new Dictionary<string, string[]> { ["parentResourceId"] = ["Related files cannot have related files."] });
            if (parent.SubjectId != request.SubjectId) return Error.Validation(new Dictionary<string, string[]> { ["subjectId"] = ["Related files must use the parent resource's subject."] });
        }
        await using var buffer = new MemoryStream((int)Math.Min(request.Length, int.MaxValue));
        await request.Content.CopyToAsync(buffer, ct);
        var bytes = buffer.ToArray();
        if (bytes.Length > Limits.MaxFileSizeBytes) return new Error(ErrorCodes.FileTooLarge, "The file exceeds the 3 MiB per-file limit.", ErrorType.PayloadTooLarge);
        if (currentUploadBytes + bytes.LongLength > Limits.MaxUserUploadBytes)
            return QuotaExceeded();
        if (isPdf && (bytes.Length < 5 || !bytes.AsSpan(0, 5).SequenceEqual("%PDF-"u8)))
            return new Error(ErrorCodes.InvalidPdfSignature, "The file does not have a valid PDF signature.", ErrorType.UnsupportedMediaType);
        if (isImage && !HasValidImageSignature(bytes, imageType.ContentType))
            return new Error(ErrorCodes.UnsupportedFileType, "The image content does not match its file type.", ErrorType.UnsupportedMediaType);
        var hash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        if (await work.Resources.HashExistsAsync(request.SubjectId, hash, ct)) return Error.Conflict(ErrorCodes.DuplicateResource, "A resource with the same content already exists in this subject.");

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var storedExtension = isPdf ? ".pdf" : isHtml ? ".html" : imageType.Extension;
        var relative = $"{now:yyyy}/{now:MM}/{Guid.NewGuid():N}{storedExtension}";
        var safeName = SanitizeFileName(request.FileName);
        await using var stream = new MemoryStream(bytes, writable: false);
        await storage.SaveAsync(stream, relative, ct);
        var resource = new Resource
        {
            Title = request.Title.Trim(), Description = request.Description?.Trim(), Category = request.Category,
            AcademicYear = request.AcademicYear, OriginalFileName = safeName, StoredFileName = relative,
            ContentType = isPdf ? PdfContentType : isImage ? imageType.ContentType : DownloadContentType, FileSize = bytes.LongLength, ContentHash = hash, UploadedAt = now,
            UploadedById = authorId!, ApprovedById = approvedById, SubjectId = request.SubjectId, ParentResourceId = request.ParentResourceId
        };
        try
        {
            await work.Resources.AddAsync(resource, ct);
            await work.SaveChangesAsync(ct);
        }
        catch (UploadQuotaExceededException)
        {
            await storage.DeleteAsync(relative, ct);
            return QuotaExceeded();
        }
        catch (UniqueConstraintViolationException ex)
        {
            await storage.DeleteAsync(relative, ct);
            if (ex.IndexName == "IX_Resources_SubjectId_NormalizedTitle") return DuplicateTitle();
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

    public async Task<Result<ResourceDto>> UpdateMetadataAsync(int id, ResourceMetadataUpdate request, CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated) return Error.Unauthorized();
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(request.Title) || request.Title.Trim().Length > Limits.MaxResourceTitleLength) errors["title"] = ["العنوان مطلوب ولازم ميعديش 50 حرف."];
        if (request.Description?.Length > 1000) errors["description"] = ["Description must not exceed 1000 characters."];
        if (!Enum.IsDefined(request.Category)) errors["category"] = ["Category is invalid."];
        if (request.AcademicYear is short updateYear && !IsValidAcademicYear(updateYear)) errors["academicYear"] = ["Enter a four-digit academic year between 2000 and next year."];
        if (errors.Count > 0) return Error.Validation(errors);
        var resource = await work.Resources.GetTrackedAsync(id, ct);
        if (resource is null) return Error.NotFound(ErrorCodes.ResourceNotFound, "The resource was not found.");
        if (!await CanManageAsync(resource, ct)) return Error.Forbidden();
        if (!currentUser.IsAdmin && !currentUser.IsCohortAdmin && request.SubjectId != resource.SubjectId) return Error.Forbidden();
        if (resource.ParentResourceId.HasValue && request.SubjectId != resource.SubjectId)
            return Error.Validation(new Dictionary<string, string[]> { ["subjectId"] = ["A related file must stay in its parent resource's subject."] });
        if (request.SubjectId != resource.SubjectId && (await work.Resources.ListRelatedAsync(id, ct)).Count > 0)
            return Error.Validation(new Dictionary<string, string[]> { ["subjectId"] = ["A resource with related files must stay in its current subject."] });
        if (currentUser.IsCohortAdmin && resource.UploadedById != currentUser.UserId && (!currentUser.SuggestedLevel.HasValue || !await work.Subjects.HasLevelAsync(resource.SubjectId, currentUser.SuggestedLevel.Value, ct))) return Error.Forbidden();
        var subject = await work.Subjects.GetByIdAsync(request.SubjectId, ct);
        if (subject is null || !subject.IsActive) return Error.NotFound(ErrorCodes.SubjectNotFound, "The subject was not found.");
        if (currentUser.IsCohortAdmin && resource.UploadedById != currentUser.UserId && (!currentUser.SuggestedLevel.HasValue || !await work.Subjects.HasLevelAsync(request.SubjectId, currentUser.SuggestedLevel.Value, ct))) return Error.Forbidden();
        if (await work.Resources.TitleExistsAsync(request.SubjectId, request.Title, ct, id)) return DuplicateTitle();
        var contentHash = resource.ContentHash;
        if (request.ExternalUrl is not null)
        {
            if (resource.ExternalUrl is null) return Error.Validation(new Dictionary<string, string[]> { ["externalUrl"] = ["Only Google Drive resources have a link."] });
            if (!Uri.TryCreate(request.ExternalUrl.Trim(), UriKind.Absolute, out var url) || url.Scheme != Uri.UriSchemeHttps
                || !string.Equals(url.Host, "drive.google.com", StringComparison.OrdinalIgnoreCase) || !url.IsDefaultPort
                || !string.IsNullOrEmpty(url.UserInfo) || url.AbsolutePath == "/" || url.AbsoluteUri.Length > 2048)
                return Error.Validation(new Dictionary<string, string[]> { ["externalUrl"] = ["Enter a Google Drive link from drive.google.com."] });
            resource.ExternalUrl = url.AbsoluteUri;
            contentHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("drive:" + url.AbsoluteUri))).ToLowerInvariant();
        }
        if (await work.Resources.HashExistsAsync(request.SubjectId, contentHash, ct, id))
            return Error.Conflict(ErrorCodes.DuplicateResource, "A resource with the same content already exists in this subject.");
        resource.ContentHash = contentHash;
        resource.Title = request.Title.Trim();
        resource.Description = request.Description?.Trim();
        resource.Category = request.Category;
        resource.AcademicYear = request.AcademicYear;
        resource.SubjectId = request.SubjectId;
        try { await work.SaveChangesAsync(ct); }
        catch (UniqueConstraintViolationException ex) when (ex.IndexName == "IX_Resources_SubjectId_NormalizedTitle") { return DuplicateTitle(); }
        var details = await work.Resources.GetWithDetailsAsync(id, ct);
        return Map(details ?? resource);
    }

    public async Task<Result<ResourceDownload>> DownloadAsync(int id, bool isAdmin, CancellationToken ct)
    {
        var resource = await work.Resources.GetWithDetailsAsync(id, ct);
        if (resource is null || (!resource.Subject.IsActive && !isAdmin)) return Error.NotFound(ErrorCodes.ResourceNotFound, "The resource was not found.");
        if (resource.ExternalUrl is not null) return Error.Validation(new Dictionary<string, string[]> { ["url"] = ["Open this resource using its Google Drive link."] });
        if (!await storage.ExistsAsync(resource.StoredFileName, ct))
        {
            logger.LogError("Stored file for resource {ResourceId} is missing", id);
            return Error.NotFound(ErrorCodes.FileMissing, "The stored file is missing.");
        }
        return new ResourceDownload(await storage.OpenReadAsync(resource.StoredFileName, ct), resource.OriginalFileName, resource.ContentType);
    }

    public async Task<Result> DeleteAsync(int id, CancellationToken ct)
    {
        var resource = await work.Resources.GetByIdAsync(id, ct);
        if (resource is null) return Error.NotFound(ErrorCodes.ResourceNotFound, "The resource was not found.");
        if (!await CanManageAsync(resource, ct)) return Error.Forbidden();
        var stored = resource.StoredFileName;
        await using var transaction = await work.BeginTransactionAsync(ct);
        await work.Resources.DetachChildrenAsync([id], ct);
        await work.SaveChangesAsync(ct);
        work.Resources.Remove(resource);
        await work.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        try { if (resource.ExternalUrl is null) await storage.DeleteAsync(stored, ct); }
        catch (Exception ex) { logger.LogWarning(ex, "Could not remove stored file for deleted resource {ResourceId}", id); }
        return Result.Success();
    }

    private async Task<bool> CanManageAsync(Resource resource, CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || string.IsNullOrWhiteSpace(currentUser.UserId)) return false;
        if (resource.UploadedById == currentUser.UserId || currentUser.IsAdmin) return true;
        return currentUser.IsCohortAdmin && currentUser.SuggestedLevel.HasValue
            && await work.Subjects.HasLevelAsync(resource.SubjectId, currentUser.SuggestedLevel.Value, ct);
    }

    private static Error DuplicateTitle() => Error.Conflict(ErrorCodes.DuplicateResourceTitle, "A resource with this title already exists in this subject.");

    private static Error QuotaExceeded() =>
        new(ErrorCodes.FileTooLarge, "Your account upload quota is 50 MiB. Delete an uploaded file to free space.", ErrorType.PayloadTooLarge);

    private static string SanitizeFileName(string fileName)
    {
        var name = Path.GetFileName(fileName).Replace('/', ' ').Replace('\\', ' ').Trim();
        name = new string(name.Where(ch => !char.IsControl(ch)).Take(255).ToArray());
        return string.IsNullOrWhiteSpace(name) ? "resource.pdf" : name;
    }

    private static bool HasValidImageSignature(ReadOnlySpan<byte> bytes, string contentType) => contentType switch
    {
        "image/jpeg" => bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF,
        "image/png" => bytes.Length >= 8 && bytes[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }),
        "image/webp" => bytes.Length >= 12 && bytes[..4].SequenceEqual("RIFF"u8) && bytes.Slice(8, 4).SequenceEqual("WEBP"u8),
        _ => false
    };

    private bool IsValidAcademicYear(short year) => year >= 2000 && year <= timeProvider.GetUtcNow().Year + 1;

    private static ResourceDto Map(Resource r) => new(r.Id, r.Title, r.Description, r.Category, r.AcademicYear, r.OriginalFileName, r.FileSize, r.UploadedAt,
        new ResourceUploaderDto(r.UploadedBy?.Id ?? r.UploadedById, r.UploadedBy?.FullName ?? string.Empty),
        new ResourceSubjectDto(r.Subject?.Id ?? r.SubjectId, r.Subject?.Code ?? string.Empty, r.Subject?.Name ?? string.Empty), r.ContentType, r.ParentResourceId, r.ExternalUrl, r.ApprovedBy is null ? null : new ResourceUploaderDto(r.ApprovedBy.Id, r.ApprovedBy.FullName));
}

