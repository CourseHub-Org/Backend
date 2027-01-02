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
        return Result<IReadOnlyList<ResourceDto>>.Success(await MapManyAsync(files, ct));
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
        if (!CanContribute()) return Error.Forbidden();
        var (errors, category) = await ValidateMetadataAsync(request.Title, request.Description, request.Category, request.AcademicYear,
            "Academic year is invalid.", null, ct);
        ValidateUploadAcademicYear(errors, request.AcademicYear);
        if (!TryGetDriveUri(request.Url, out var url))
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
            Title = request.Title.Trim(), Description = request.Description?.Trim(), Category = category,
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
        return await MapAsync(await work.Resources.GetWithDetailsAsync(resource.Id, ct) ?? resource, ct);
    }

    public async Task<Result<PagedResult<ResourceDto>>> ListBySubjectAsync(int subjectId, string? order, int page, int pageSize, bool isAdmin, CancellationToken ct)
    {
        var subject = await work.Subjects.GetByIdAsync(subjectId, ct);
        if (subject is null || (!subject.IsActive && !isAdmin)) return Error.NotFound(ErrorCodes.SubjectNotFound, "The subject was not found.");
        return await SearchAsync(null, order, subjectId, null, page, pageSize, isAdmin, ct);
    }

    public async Task<Result<PagedResult<ResourceDto>>> SearchAsync(string? query, string? order, int? subjectId, string? category, int page, int pageSize, bool isAdmin, CancellationToken ct)
    {
        if (!Enum.TryParse<SortOrder>(order ?? "desc", true, out var sort))
            return new Error(ErrorCodes.InvalidSortOrder, "Order must be 'asc' or 'desc'.", ErrorType.Validation);
        page = Math.Max(page, 1); pageSize = Math.Clamp(pageSize, 1, Limits.MaxPageSize);
        var rows = await work.Resources.SearchAsync(new ResourceSearchCriteria(query, subjectId, category, sort, page, pageSize, isAdmin), ct);
        return new PagedResult<ResourceDto>(await MapManyAsync(rows.Items, ct), rows.Page, rows.PageSize, rows.TotalCount, rows.TotalPages, rows.Message);
    }

    public async Task<Result<ResourceDto>> GetAsync(int id, bool isAdmin, CancellationToken ct)
    {
        var resource = await work.Resources.GetWithDetailsAsync(id, ct);
        if (resource is null || (!resource.Subject.IsActive && !isAdmin)) return Error.NotFound(ErrorCodes.ResourceNotFound, "The resource was not found.");
        return await MapAsync(resource, ct);
    }

    public Task<Result<ResourceDto>> UploadAsync(ResourceUpload request, CancellationToken ct) =>
        UploadCoreAsync(request, currentUser.UserId, null, ct);

    public Task<Result<ResourceDto>> PublishUploadAsync(ResourceUpload request, string authorId, string? approvedById, CancellationToken ct) =>
        currentUser.IsAdmin || currentUser.IsCohortAdmin
            ? UploadCoreAsync(request, authorId, approvedById, ct)
            : Task.FromResult(Result<ResourceDto>.Failure(Error.Forbidden()));

    private async Task<Result<ResourceDto>> UploadCoreAsync(ResourceUpload request, string? authorId, string? approvedById, CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || string.IsNullOrWhiteSpace(currentUser.UserId)) return Error.Unauthorized();
        if (!CanContribute()) return Error.Forbidden();
        var (errors, category) = await ValidateMetadataAsync(request.Title, request.Description, request.Category, request.AcademicYear,
            "Enter a four-digit academic year between 2000 and next year.", null, ct);
        ValidateUploadAcademicYear(errors, request.AcademicYear);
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
            Title = request.Title.Trim(), Description = request.Description?.Trim(), Category = category,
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
        return await MapAsync(details ?? resource, ct);
    }

    public async Task<Result<ResourceDto>> UpdateMetadataAsync(int id, ResourceMetadataUpdate request, CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated) return Error.Unauthorized();
        var resource = await work.Resources.GetTrackedAsync(id, ct);
        if (resource is null) return Error.NotFound(ErrorCodes.ResourceNotFound, "The resource was not found.");
        if (!await CanManageAsync(resource, ct)) return Error.Forbidden();
        var (errors, category) = await ValidateMetadataAsync(request.Title, request.Description, request.Category, request.AcademicYear,
            "Enter a four-digit academic year between 2000 and next year.", resource.Category, ct);
        if (errors.Count > 0) return Error.Validation(errors);
        if (request.IsWebOnly.HasValue && !currentUser.IsAdmin) return Error.Forbidden();
        if (request.IsWebOnly == true && resource.ExternalUrl is not null)
            return Error.Validation(new Dictionary<string, string[]> { ["isWebOnly"] = ["Web-only access is not supported for Google Drive links."] });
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
            if (!TryGetDriveUri(request.ExternalUrl, out var url))
                return Error.Validation(new Dictionary<string, string[]> { ["externalUrl"] = ["Enter a Google Drive link from drive.google.com."] });
            resource.ExternalUrl = url!.AbsoluteUri;
            contentHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("drive:" + url.AbsoluteUri))).ToLowerInvariant();
        }
        if (await work.Resources.HashExistsAsync(request.SubjectId, contentHash, ct, id))
            return Error.Conflict(ErrorCodes.DuplicateResource, "A resource with the same content already exists in this subject.");
        resource.ContentHash = contentHash;
        resource.Title = request.Title.Trim();
        resource.Description = request.Description?.Trim();
        resource.Category = category;
        resource.AcademicYear = request.AcademicYear;
        resource.SubjectId = request.SubjectId;
        if (request.IsWebOnly.HasValue) resource.IsWebOnly = request.IsWebOnly.Value;
        try { await work.SaveChangesAsync(ct); }
        catch (UniqueConstraintViolationException ex) when (ex.IndexName == "IX_Resources_SubjectId_NormalizedTitle") { return DuplicateTitle(); }
        var details = await work.Resources.GetWithDetailsAsync(id, ct);
        return await MapAsync(details ?? resource, ct);
    }

    public async Task<Result<ResourceDto>> ReplaceStoredFileAsync(int id, Stream content, string fileName, string contentType, long length, CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || string.IsNullOrWhiteSpace(currentUser.UserId)) return Error.Unauthorized();
        var resource = await work.Resources.GetTrackedAsync(id, ct);
        if (resource is null) return Error.NotFound(ErrorCodes.ResourceNotFound, "The resource was not found.");
        if (!await CanManageAsync(resource, ct)) return Error.Forbidden();
        if (resource.ExternalUrl is not null)
            return Error.Validation(new Dictionary<string, string[]> { ["file"] = ["File replacement is only supported for uploaded files, not Google Drive links."] });
        if (length <= 0) return new Error(ErrorCodes.FileRequired, "A non-empty PDF, HTML, or image file is required.", ErrorType.Validation);
        if (length > Limits.MaxFileSizeBytes) return new Error(ErrorCodes.FileTooLarge, "The file exceeds the 3 MiB per-file limit.", ErrorType.PayloadTooLarge);
        var currentUploadBytes = await work.Resources.SumFileSizesByUploaderAsync(resource.UploadedById, ct);
        if (currentUploadBytes - resource.FileSize + length > Limits.MaxUserUploadBytes)
            return QuotaExceeded();

        var extension = Path.GetExtension(fileName);
        var isPdf = string.Equals(extension, ".pdf", StringComparison.OrdinalIgnoreCase);
        var isHtml = string.Equals(extension, ".html", StringComparison.OrdinalIgnoreCase)
            || string.Equals(extension, ".htm", StringComparison.OrdinalIgnoreCase);
        var isImage = ImageTypes.TryGetValue(extension, out var imageType);
        if ((!isPdf && !isHtml && !isImage)
            || (isPdf && !string.Equals(contentType, PdfContentType, StringComparison.OrdinalIgnoreCase))
            || (isImage && !string.Equals(contentType, imageType.ContentType, StringComparison.OrdinalIgnoreCase)))
            return new Error(ErrorCodes.UnsupportedFileType, "Only PDF, HTML, JPG, PNG, and WEBP files are supported.", ErrorType.UnsupportedMediaType);

        await using var buffer = new MemoryStream((int)Math.Min(length, int.MaxValue));
        await content.CopyToAsync(buffer, ct);
        var bytes = buffer.ToArray();
        if (bytes.Length > Limits.MaxFileSizeBytes) return new Error(ErrorCodes.FileTooLarge, "The file exceeds the 3 MiB per-file limit.", ErrorType.PayloadTooLarge);
        if (currentUploadBytes - resource.FileSize + bytes.LongLength > Limits.MaxUserUploadBytes)
            return QuotaExceeded();
        if (isPdf && (bytes.Length < 5 || !bytes.AsSpan(0, 5).SequenceEqual("%PDF-"u8)))
            return new Error(ErrorCodes.InvalidPdfSignature, "The file does not have a valid PDF signature.", ErrorType.UnsupportedMediaType);
        if (isImage && !HasValidImageSignature(bytes, imageType.ContentType))
            return new Error(ErrorCodes.UnsupportedFileType, "The image content does not match its file type.", ErrorType.UnsupportedMediaType);

        var hash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        if (await work.Resources.HashExistsAsync(resource.SubjectId, hash, ct, id))
            return Error.Conflict(ErrorCodes.DuplicateResource, "A resource with the same content already exists in this subject.");

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var storedExtension = isPdf ? ".pdf" : isHtml ? ".html" : imageType.Extension;
        var relative = $"{now:yyyy}/{now:MM}/{Guid.NewGuid():N}{storedExtension}";
        var safeName = SanitizeFileName(fileName);
        var previousStored = resource.StoredFileName;
        await using var stream = new MemoryStream(bytes, writable: false);
        await storage.SaveAsync(stream, relative, ct);

        resource.OriginalFileName = safeName;
        resource.StoredFileName = relative;
        resource.ContentType = isPdf ? PdfContentType : isImage ? imageType.ContentType : DownloadContentType;
        resource.FileSize = bytes.LongLength;
        resource.ContentHash = hash;
        try
        {
            await work.SaveChangesAsync(ct);
        }
        catch (UploadQuotaExceededException)
        {
            await storage.DeleteAsync(relative, ct);
            return QuotaExceeded();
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

        try { await storage.DeleteAsync(previousStored, ct); }
        catch (Exception ex) { logger.LogWarning(ex, "Could not remove replaced stored file for resource {ResourceId}", id); }

        var details = await work.Resources.GetWithDetailsAsync(id, ct);
        logger.LogInformation("Resource {ResourceId} file replaced by {UserId}, {FileSize} bytes", id, currentUser.UserId, resource.FileSize);
        return await MapAsync(details ?? resource, ct);
    }

    public async Task<Result<ResourceDto>> SetWebOnlyAsync(int id, bool isWebOnly, CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated) return Error.Unauthorized();
        if (!currentUser.IsAdmin) return Error.Forbidden();
        var resource = await work.Resources.GetTrackedAsync(id, ct);
        if (resource is null) return Error.NotFound(ErrorCodes.ResourceNotFound, "The resource was not found.");
        if (resource.ExternalUrl is not null)
            return Error.Validation(new Dictionary<string, string[]> { ["isWebOnly"] = ["Web-only access is not supported for Google Drive links."] });
        resource.IsWebOnly = isWebOnly;
        await work.SaveChangesAsync(ct);
        var details = await work.Resources.GetWithDetailsAsync(id, ct);
        return await MapAsync(details ?? resource, ct);
    }

    public async Task<Result<ResourceDownload>> DownloadAsync(int id, bool isAdmin, CancellationToken ct, bool inline = false)
    {
        var resource = await work.Resources.GetWithDetailsAsync(id, ct);
        if (resource is null || (!resource.Subject.IsActive && !isAdmin)) return Error.NotFound(ErrorCodes.ResourceNotFound, "The resource was not found.");
        if (resource.ExternalUrl is not null) return Error.Validation(new Dictionary<string, string[]> { ["url"] = ["Open this resource using its Google Drive link."] });
        if (resource.IsWebOnly && !isAdmin)
        {
            if (!inline) return Error.Forbidden();
            if (!currentUser.IsAuthenticated) return Error.Unauthorized();
        }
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

    private bool CanContribute() =>
        currentUser.IsAdmin || currentUser.IsCohortAdmin || Roles.IsStudentAccount(currentUser.Role);

    private async Task<bool> CanManageAsync(Resource resource, CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || string.IsNullOrWhiteSpace(currentUser.UserId)) return false;
        if (resource.UploadedById == currentUser.UserId || currentUser.IsAdmin) return true;
        return currentUser.IsCohortAdmin && currentUser.SuggestedLevel.HasValue
            && await work.Subjects.HasLevelAsync(resource.SubjectId, currentUser.SuggestedLevel.Value, ct);
    }

    private static Error DuplicateTitle() => Error.Conflict(ErrorCodes.DuplicateResourceTitle, "A resource with this title already exists in this subject.");

    private async Task<(Dictionary<string, string[]> Errors, string Category)> ValidateMetadataAsync(string title, string? description, string? category,
        short? academicYear, string academicYearError, string? existingCategory, CancellationToken ct)
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(title) || title.Trim().Length > Limits.MaxResourceTitleLength)
            errors["title"] = ["العنوان مطلوب ولازم ميعديش 50 حرف."];
        if (description?.Length > 1000) errors["description"] = ["Description must not exceed 1000 characters."];
        var code = category?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(code))
        {
            errors["category"] = ["Category is required."];
        }
        else
        {
            var isUnchanged = existingCategory is not null && string.Equals(existingCategory, code, StringComparison.OrdinalIgnoreCase);
            FileType? fileType = null;
            var lookupFailed = false;
            try
            {
                fileType = await work.FileTypes.FindByCodeAsync(code, ct);
            }
            catch (Exception ex)
            {
                lookupFailed = true;
                logger.LogWarning(ex, "Could not query FileTypes table; falling back to built-in file types.");
            }

            if (lookupFailed)
            {
                var builtIn = BuiltInFileTypes.All.FirstOrDefault(x => string.Equals(x.Code, code, StringComparison.OrdinalIgnoreCase));
                if (builtIn.Code is null && !isUnchanged)
                    errors["category"] = ["Category is invalid."];
                else if (builtIn.Code is not null)
                    code = builtIn.Code;
            }
            else if (fileType is not null)
            {
                if (!fileType.IsActive && !isUnchanged)
                    errors["category"] = ["Category is invalid."];
                else if (fileType.IsAdminOnly && !currentUser.IsAdmin && !isUnchanged)
                    errors["category"] = ["Only super administrators can use this file type."];
                else
                    code = fileType.Code;
            }
            else
            {
                var builtIn = BuiltInFileTypes.All.FirstOrDefault(x => string.Equals(x.Code, code, StringComparison.OrdinalIgnoreCase));
                if (builtIn.Code is not null)
                    code = builtIn.Code;
                else if (!isUnchanged)
                    errors["category"] = ["Category is invalid."];
            }
        }
        if (academicYear is short year && !IsValidAcademicYear(year)) errors["academicYear"] = [academicYearError];
        return (errors, code);
    }

    private static bool TryGetDriveUri(string? value, out Uri? url)
    {
        if (!Uri.TryCreate(value?.Trim(), UriKind.Absolute, out url) || url is null || url.Scheme != Uri.UriSchemeHttps
            || !string.Equals(url.Host, "drive.google.com", StringComparison.OrdinalIgnoreCase) || !url.IsDefaultPort
            || !string.IsNullOrEmpty(url.UserInfo) || url.AbsolutePath == "/" || url.AbsoluteUri.Length > 2048)
        {
            url = null;
            return false;
        }
        return true;
    }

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

    private void ValidateUploadAcademicYear(Dictionary<string, string[]> errors, short? academicYear)
    {
        var latest = timeProvider.GetUtcNow().Year - 1;
        if (academicYear is short year && (year < 2023 || year > latest))
            errors["academicYear"] = [$"Academic year must be between 2023 and {latest}."];
    }

    private async Task<IReadOnlyList<ResourceDto>> MapManyAsync(IReadOnlyCollection<Resource> resources, CancellationToken ct)
    {
        var userIds = resources.SelectMany(r => new[] { r.UploadedBy?.Id ?? r.UploadedById, r.ApprovedBy?.Id ?? r.ApprovedById })
            .OfType<string>().Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal).ToArray();
        var badges = await work.Users.GetPublicAdminBadgesAsync(userIds, ct);
        return resources.Select(resource => Map(resource, badges)).ToArray();
    }

    private async Task<ResourceDto> MapAsync(Resource resource, CancellationToken ct) =>
        (await MapManyAsync([resource], ct))[0];

    private static ResourceDto Map(Resource r, IReadOnlyDictionary<string, string> badges)
    {
        var uploaderId = r.UploadedBy?.Id ?? r.UploadedById;
        var approverId = r.ApprovedBy?.Id ?? r.ApprovedById;
        return new ResourceDto(r.Id, r.Title, r.Description, r.Category, r.AcademicYear, r.OriginalFileName, r.FileSize, r.UploadedAt,
            new ResourceUploaderDto(uploaderId, r.UploadedBy?.FullName ?? string.Empty, badges.GetValueOrDefault(uploaderId)),
            new ResourceSubjectDto(r.Subject?.Id ?? r.SubjectId, r.Subject?.Code ?? string.Empty, r.Subject?.Name ?? string.Empty), r.ContentType, r.ParentResourceId, r.ExternalUrl,
            r.ApprovedBy is null ? null : new ResourceUploaderDto(approverId!, r.ApprovedBy.FullName, badges.GetValueOrDefault(approverId!)), r.IsWebOnly);
    }
}

