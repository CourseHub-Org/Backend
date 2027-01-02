using CourseHub.BLL.Abstractions;
using CourseHub.BLL.DTOs.Resources;
using CourseHub.BLL.Results;
using CourseHub.DAL;
using CourseHub.Domain.Constants;
using CourseHub.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CourseHub.Services;

public sealed record ChangeReceipt(int RequestId, string Status, int? ResourceId = null);
public sealed record ChangeItem(int Id, string Kind, string Status, string Title, int SubjectId, string Subject,
    string RequesterId, string Requester, string? ReviewedById, string? ReviewedBy,
    string? FileName, string? ExternalUrl, int? ResourceId, string? RejectionReason, DateTime CreatedAt);
public sealed record ChangePage(IReadOnlyList<ChangeItem> Items, int Page, int PageSize, int TotalCount, int TotalPages);
public sealed record StagedChangeFile(string Path, string? ContentType, string? FileName);

public sealed class ResourceChangeQueue(AppDbContext db, IFileStorage storage, ICurrentUser user,
    IResourceService resources, NotificationService notifications, ILogger<ResourceChangeQueue> logger)
{
    private static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase)
        { ".pdf", ".html", ".htm", ".jpg", ".jpeg", ".png", ".webp" };

    private async Task<IQueryable<ResourceChangeRequest>> ReviewableAsync(CancellationToken ct)
    {
        var query = db.ResourceChangeRequests.AsQueryable();
        if (user.IsAdmin) return query;
        if (!user.IsCohortAdmin || !user.SuggestedLevel.HasValue || user.UserId == null) return query.Where(r => false);
        var specialization = await db.Users.Where(u => u.Id == user.UserId).Select(u => u.SpecializationId).SingleOrDefaultAsync(ct);
        var level = user.SuggestedLevel.Value;
        if (!specialization.HasValue) return query.Where(r => false);
        return query.Where(r => r.Subject.SubjectSpecializations.Any(s => s.Level == level && s.SpecializationId == specialization.Value));
    }

    public async Task<IReadOnlyList<ChangeItem>> ListMineAsync(string userId, CancellationToken ct) =>
        await Project(db.ResourceChangeRequests.AsNoTracking().Where(r => r.RequesterId == userId)
            .OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id)).ToListAsync(ct);

    public async Task<ChangePage> ListReviewableAsync(int page, int pageSize, ChangeStatus? status, CancellationToken ct)
    {
        var query = (await ReviewableAsync(ct)).AsNoTracking();
        if (status == ChangeStatus.Pending)
            query = query.Where(r => r.Status == ChangeStatus.Pending || r.Status == ChangeStatus.Processing);
        else if (status.HasValue)
            query = query.Where(r => r.Status == status.Value);
        var total = await query.CountAsync(ct);
        var items = await Project(query.OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)).ToListAsync(ct);
        return new ChangePage(items, page, pageSize, total, Math.Max(1, (int)Math.Ceiling(total / (double)pageSize)));
    }

    public async Task<StagedChangeFile?> GetReviewableFileAsync(int id, CancellationToken ct)
    {
        var row = await (await ReviewableAsync(ct)).AsNoTracking().SingleOrDefaultAsync(r => r.Id == id, ct);
        return row?.StoredPath is null ? null : new StagedChangeFile(row.StoredPath, row.ContentType, row.FileName);
    }

    private IQueryable<ChangeItem> Project(IQueryable<ResourceChangeRequest> query) =>
        query.Select(r => new ChangeItem(r.Id, r.Kind.ToString(), r.Status.ToString(), r.Title, r.SubjectId, r.Subject.Name,
            r.RequesterId, r.Requester.FullName, r.ReviewedById,
            r.ReviewedById == null ? null : db.Users.Where(u => u.Id == r.ReviewedById).Select(u => u.FullName).FirstOrDefault(),
            r.FileName, r.ExternalUrl, r.ResourceId, r.RejectionReason, r.CreatedAt));

    private async Task<bool> CanReviewSubjectAsync(int subjectId, CancellationToken ct)
    {
        if (user.IsAdmin) return true;
        if (!user.IsCohortAdmin || !user.SuggestedLevel.HasValue || user.UserId == null) return false;
        var specialization = await db.Users.Where(u => u.Id == user.UserId).Select(u => u.SpecializationId).SingleOrDefaultAsync(ct);
        return specialization.HasValue && await db.SubjectSpecializations.AnyAsync(s => s.SubjectId == subjectId &&
            s.Level == user.SuggestedLevel.Value && s.SpecializationId == specialization.Value, ct);
    }

    private async Task<bool> CanPublishImmediatelyAsync(int subjectId, CancellationToken ct) =>
        (user.IsAdmin || user.IsCohortAdmin) && await CanReviewSubjectAsync(subjectId, ct);

    private async Task<Error?> ValidateAsync(string title, int subjectId, CancellationToken ct)
    {
        if (!user.IsAuthenticated || string.IsNullOrWhiteSpace(user.UserId)) return Error.Unauthorized();
        if (string.IsNullOrWhiteSpace(title) || title.Trim().Length > Limits.MaxResourceTitleLength)
            return Error.Validation(new Dictionary<string, string[]> { ["title"] = ["العنوان مطلوب ولازم ميعديش 50 حرف."] });
        if (!await db.Subjects.AnyAsync(s => s.Id == subjectId && s.IsActive, ct))
            return Error.NotFound("subject_not_found", "Subject not found.");
        var normalized = title.Trim().ToUpperInvariant();
        if (await db.Resources.AnyAsync(r => r.SubjectId == subjectId && EF.Property<string>(r, "NormalizedTitle") == normalized, ct) ||
            await db.ResourceChangeRequests.AnyAsync(r => r.SubjectId == subjectId && r.Kind != ChangeKind.Delete && r.Kind != ChangeKind.ReplaceFile &&
                (r.Status == ChangeStatus.Pending || r.Status == ChangeStatus.Processing) && r.Title.ToUpper() == normalized, ct))
            return Error.Conflict(ErrorCodes.DuplicateResourceTitle, "A resource with this title already exists in this subject.");
        return null;
    }

    private async Task<(Error? Error, string Code)> ValidateCategoryAsync(string? category, CancellationToken ct)
    {
        var code = category?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(code))
            return (Error.Validation(new Dictionary<string, string[]> { ["category"] = ["Category is required."] }), code);

        FileType? fileType = null;
        var lookupFailed = false;
        try
        {
            fileType = await db.FileTypes.AsNoTracking().FirstOrDefaultAsync(x => x.Code == code, ct);
        }
        catch (Exception ex)
        {
            lookupFailed = true;
            logger.LogWarning(ex, "Could not query FileTypes table; falling back to built-in file types.");
        }

        if (lookupFailed || fileType is null)
        {
            var builtIn = BuiltInFileTypes.All.FirstOrDefault(x => string.Equals(x.Code, code, StringComparison.OrdinalIgnoreCase));
            if (builtIn.Code is null)
                return (Error.Validation(new Dictionary<string, string[]> { ["category"] = ["Category is invalid."] }), code);
            return (null, builtIn.Code);
        }

        if (!fileType.IsActive)
            return (Error.Validation(new Dictionary<string, string[]> { ["category"] = ["Category is invalid."] }), code);
        if (fileType.IsAdminOnly && !user.IsAdmin)
            return (Error.Validation(new Dictionary<string, string[]> { ["category"] = ["Only super administrators can use this file type."] }), code);
        return (null, fileType.Code);
    }

    public async Task<Result<ChangeReceipt>> UploadAsync(ResourceUpload input, CancellationToken ct)
    {
        if (await ValidateAsync(input.Title, input.SubjectId, ct) is { } error) return error;
        if (ValidateUploadYear(input.AcademicYear) is { } yearError) return yearError;
        var (catError, categoryCode) = await ValidateCategoryAsync(input.Category, ct);
        if (catError is not null) return catError;
        var ext = Path.GetExtension(input.FileName);
        if (!Extensions.Contains(ext) || Path.GetFileName(input.FileName).Length > 255 || input.ContentType?.Length > 100 ||
            input.Length <= 0 || input.Length > Limits.MaxFileSizeBytes || input.Description?.Length > 1000)
            return Error.Validation(new Dictionary<string, string[]> { ["file"] = ["Invalid file or metadata."] });
        input = input with { Category = categoryCode };
        if (await CanPublishImmediatelyAsync(input.SubjectId, ct))
        {
            var published = await resources.PublishUploadAsync(input, user.UserId!, user.UserId, ct);
            return published.IsSuccess
                ? new ChangeReceipt(0, ChangeStatus.Approved.ToString(), published.Value.Id)
                : published.Error!;
        }
        if (user.IsAdmin || user.IsCohortAdmin) return Error.Forbidden();
        var path = $"moderation/{Guid.NewGuid():N}{ext.ToLowerInvariant()}";
        await storage.SaveAsync(input.Content, path, ct);
        var row = new ResourceChangeRequest { Kind = ChangeKind.Upload, RequesterId = user.UserId!,
            SubjectId = input.SubjectId, ParentResourceId = input.ParentResourceId, Title = input.Title.Trim(),
            Description = input.Description?.Trim(), Category = categoryCode, AcademicYear = input.AcademicYear,
            FileName = Path.GetFileName(input.FileName), ContentType = input.ContentType, Length = input.Length,
            StoredPath = path, CreatedAt = DateTime.UtcNow };
        try { db.ResourceChangeRequests.Add(row); await db.SaveChangesAsync(ct); }
        catch { await storage.DeleteAsync(path, CancellationToken.None); throw; }
        await notifications.NotifyReviewersAsync(row.SubjectId, user.UserId, NotificationKind.ResourceRequest,
            "\u0637\u0644\u0628 \u0645\u0631\u0627\u062c\u0639\u0629 \u062c\u062f\u064a\u062f", $"\u0641\u064a \u0637\u0644\u0628 \u0631\u0641\u0639 \u062c\u062f\u064a\u062f: {row.Title}", "#admin/changes", ct);
        return new ChangeReceipt(row.Id, row.Status.ToString());
    }

    public async Task<Result<ChangeReceipt>> DriveAsync(DriveLinkUpload input, CancellationToken ct)
    {
        if (await ValidateAsync(input.Title, input.SubjectId, ct) is { } error) return error;
        if (ValidateUploadYear(input.AcademicYear) is { } yearError) return yearError;
        var (catError, categoryCode) = await ValidateCategoryAsync(input.Category, ct);
        if (catError is not null) return catError;
        if (input.Description?.Length > 1000 ||
            !Uri.TryCreate(input.Url?.Trim(), UriKind.Absolute, out var url) || url.Scheme != Uri.UriSchemeHttps ||
            !string.Equals(url.Host, "drive.google.com", StringComparison.OrdinalIgnoreCase) ||
            !url.IsDefaultPort || !string.IsNullOrEmpty(url.UserInfo) || url.AbsolutePath == "/" || url.AbsoluteUri.Length > 2048)
            return Error.Validation(new Dictionary<string, string[]> { ["url"] = ["Invalid link or metadata."] });
        input = input with { Category = categoryCode };
        if (await CanPublishImmediatelyAsync(input.SubjectId, ct))
        {
            var published = await resources.PublishDriveLinkAsync(input, user.UserId!, user.UserId, ct);
            return published.IsSuccess
                ? new ChangeReceipt(0, ChangeStatus.Approved.ToString(), published.Value.Id)
                : published.Error!;
        }
        if (user.IsAdmin || user.IsCohortAdmin) return Error.Forbidden();
        var row = new ResourceChangeRequest { Kind = ChangeKind.DriveLink, RequesterId = user.UserId!,
            SubjectId = input.SubjectId, ParentResourceId = input.ParentResourceId, Title = input.Title.Trim(),
            Description = input.Description?.Trim(), Category = categoryCode, AcademicYear = input.AcademicYear,
            ExternalUrl = input.Url.Trim(), CreatedAt = DateTime.UtcNow };
        db.ResourceChangeRequests.Add(row);
        await db.SaveChangesAsync(ct);
        await notifications.NotifyReviewersAsync(row.SubjectId, user.UserId, NotificationKind.ResourceRequest,
            "\u0637\u0644\u0628 \u0645\u0631\u0627\u062c\u0639\u0629 \u062c\u062f\u064a\u062f", $"\u0641\u064a \u0637\u0644\u0628 \u0646\u0634\u0631 \u0631\u0627\u0628\u0637 \u062c\u062f\u064a\u062f: {row.Title}", "#admin/changes", ct);
        return new ChangeReceipt(row.Id, row.Status.ToString());
    }

    private static Error? ValidateUploadYear(short? academicYear)
    {
        var latest = DateTime.UtcNow.Year - 1;
        return academicYear is short year && (year < 2023 || year > latest)
            ? Error.Validation(new Dictionary<string, string[]> { ["academicYear"] = [$"Academic year must be between 2023 and {latest}."] })
            : null;
    }

    public async Task<Result<ChangeReceipt>> ReplaceFileAsync(int id, Stream content, string fileName, string contentType, long length, CancellationToken ct)
    {
        if (!user.IsAuthenticated || string.IsNullOrWhiteSpace(user.UserId)) return Error.Unauthorized();
        var resource = await db.Resources.AsNoTracking().SingleOrDefaultAsync(r => r.Id == id, ct);
        if (resource is null) return Error.NotFound("resource_not_found", "Resource not found.");
        if (resource.ExternalUrl is not null)
            return Error.Validation(new Dictionary<string, string[]> { ["file"] = ["File replacement is only supported for uploaded files, not Google Drive links."] });
        var isOwner = string.Equals(resource.UploadedById, user.UserId, StringComparison.Ordinal);
        var canReview = await CanReviewSubjectAsync(resource.SubjectId, ct);
        if (!isOwner && !canReview) return Error.Forbidden();

        var ext = Path.GetExtension(fileName);
        if (!Extensions.Contains(ext) || Path.GetFileName(fileName).Length > 255 || contentType?.Length > 100 ||
            length <= 0 || length > Limits.MaxFileSizeBytes)
            return Error.Validation(new Dictionary<string, string[]> { ["file"] = ["Invalid file. Supported types: PDF, HTML, JPG, PNG, WEBP up to 3 MiB."] });

        if (user.IsAdmin || (user.IsCohortAdmin && (isOwner || canReview)))
        {
            var replaced = await resources.ReplaceStoredFileAsync(id, content, fileName, contentType ?? string.Empty, length, ct);
            return replaced.IsSuccess
                ? new ChangeReceipt(0, ChangeStatus.Approved.ToString(), replaced.Value.Id)
                : replaced.Error!;
        }

        if (await db.ResourceChangeRequests.AnyAsync(r => r.Kind == ChangeKind.ReplaceFile && r.ResourceId == id &&
                (r.Status == ChangeStatus.Pending || r.Status == ChangeStatus.Processing), ct))
            return Error.Conflict("pending_replace", "A file replacement request is already pending for this resource.");

        var path = $"moderation/{Guid.NewGuid():N}{ext.ToLowerInvariant()}";
        await storage.SaveAsync(content, path, ct);
        var row = new ResourceChangeRequest
        {
            Kind = ChangeKind.ReplaceFile,
            RequesterId = user.UserId!,
            ResourceId = id,
            SubjectId = resource.SubjectId,
            Title = resource.Title,
            Description = resource.Description,
            Category = resource.Category,
            AcademicYear = resource.AcademicYear,
            FileName = Path.GetFileName(fileName),
            ContentType = contentType,
            Length = length,
            StoredPath = path,
            CreatedAt = DateTime.UtcNow
        };
        try { db.ResourceChangeRequests.Add(row); await db.SaveChangesAsync(ct); }
        catch { await storage.DeleteAsync(path, CancellationToken.None); throw; }
        await notifications.NotifyReviewersAsync(row.SubjectId, user.UserId, NotificationKind.ResourceRequest,
            "\u0637\u0644\u0628 \u0627\u0633\u062a\u0628\u062f\u0627\u0644 \u0645\u0644\u0641", $"\u0641\u064a \u0637\u0644\u0628 \u0627\u0633\u062a\u0628\u062f\u0627\u0644 \u0645\u0644\u0641: {row.Title}", "#admin/changes", ct);
        return new ChangeReceipt(row.Id, row.Status.ToString());
    }

    public async Task<Result<ChangeReceipt>> DeleteAsync(int id, CancellationToken ct)
    {
        if (!user.IsAuthenticated || string.IsNullOrWhiteSpace(user.UserId)) return Error.Unauthorized();
        if (user.IsAdmin)
        {
            var deleted = await resources.DeleteAsync(id, ct);
            return deleted.IsSuccess
                ? new ChangeReceipt(0, ChangeStatus.Approved.ToString(), id)
                : deleted.Error!;
        }
        var resource = await db.Resources.AsNoTracking().SingleOrDefaultAsync(r => r.Id == id, ct);
        if (resource == null) return Error.NotFound("resource_not_found", "Resource not found.");
        if (resource.UploadedById != user.UserId && !await CanReviewSubjectAsync(resource.SubjectId, ct)) return Error.Forbidden();
        if (await db.ResourceChangeRequests.AnyAsync(r => r.Kind == ChangeKind.Delete && r.ResourceId == id &&
                (r.Status == ChangeStatus.Pending || r.Status == ChangeStatus.Processing), ct))
            return Error.Conflict("pending_delete", "A deletion request is already pending.");
        var row = new ResourceChangeRequest { Kind = ChangeKind.Delete, RequesterId = user.UserId!,
            ResourceId = id, SubjectId = resource.SubjectId, Title = resource.Title, Category = resource.Category,
            CreatedAt = DateTime.UtcNow };
        db.ResourceChangeRequests.Add(row);
        await db.SaveChangesAsync(ct);
        await notifications.NotifyReviewersAsync(row.SubjectId, user.UserId, NotificationKind.ResourceRequest,
            "\u0637\u0644\u0628 \u0645\u0631\u0627\u062c\u0639\u0629 \u062c\u062f\u064a\u062f", $"\u0641\u064a \u0637\u0644\u0628 \u062d\u0630\u0641 \u0645\u0644\u0641: {row.Title}", "#admin/changes", ct);
        return new ChangeReceipt(row.Id, row.Status.ToString());
    }

    public async Task<Result<ChangeReceipt>> ReviewAsync(int id, bool approve, string? reason, CancellationToken ct)
    {
        var row = await db.ResourceChangeRequests.SingleOrDefaultAsync(r => r.Id == id, ct);
        if (row == null) return Error.NotFound("request_not_found", "Request not found.");
        if (!await CanReviewSubjectAsync(row.SubjectId, ct)) return Error.Forbidden();
        if (row.Status != ChangeStatus.Pending) return Error.Conflict("already_reviewed", "This request was already reviewed.");
        if (!approve && (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 1000))
            return Error.Validation(new Dictionary<string, string[]> { ["reason"] = ["A rejection reason is required."] });
        row.Status = ChangeStatus.Processing;
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Error.Conflict("already_reviewed", "This request is being reviewed."); }
        try
        {
            if (approve)
            {
                Result result;
                if (row.Kind == ChangeKind.Delete)
                    result = await resources.DeleteAsync(row.ResourceId!.Value, ct);
                else if (row.Kind == ChangeKind.ReplaceFile)
                {
                    await using var stream = await storage.OpenReadAsync(row.StoredPath!, ct);
                    result = await resources.ReplaceStoredFileAsync(row.ResourceId!.Value, stream, row.FileName!, row.ContentType!, row.Length, ct);
                }
                else if (row.Kind == ChangeKind.DriveLink)
                    result = await resources.PublishDriveLinkAsync(new DriveLinkUpload(row.Title, row.Description, row.Category,
                        row.AcademicYear, row.SubjectId, row.ExternalUrl!, row.ParentResourceId), row.RequesterId, user.UserId, ct);
                else
                {
                    await using var stream = await storage.OpenReadAsync(row.StoredPath!, ct);
                    result = await resources.PublishUploadAsync(new ResourceUpload(row.Title, row.Description, row.Category,
                        row.AcademicYear, row.SubjectId, stream, row.FileName!, row.ContentType!, row.Length, row.ParentResourceId), row.RequesterId, user.UserId, ct);
                }
                if (!result.IsSuccess)
                {
                    // A failed publish can leave an added resource tracked after a database conflict.
                    db.ChangeTracker.Clear();
                    row = await db.ResourceChangeRequests.SingleAsync(r => r.Id == id, ct);
                    row.Status = ChangeStatus.Pending;
                    await db.SaveChangesAsync(ct);
                    return result.Error!;
                }
                if (result is Result<ResourceDto> published) row.ResourceId = published.Value.Id;
            }
            row.Status = approve ? ChangeStatus.Approved : ChangeStatus.Rejected;
            row.RejectionReason = approve ? null : reason!.Trim();
            row.ReviewedAt = DateTime.UtcNow;
            row.ReviewedById = user.UserId;
            await db.SaveChangesAsync(ct);
        }
        catch
        {
            row.Status = ChangeStatus.Pending;
            await db.SaveChangesAsync(CancellationToken.None);
            throw;
        }
        if (row.StoredPath != null)
        {
            try { await storage.DeleteAsync(row.StoredPath, CancellationToken.None); }
            catch (Exception ex) { logger.LogWarning(ex, "Could not remove staged file for request {Id}", id); }
        }
        var title = approve ? "\u0627\u062a\u0648\u0627\u0641\u0642 \u0639\u0644\u0649 \u0637\u0644\u0628\u0643" : "\u0627\u062a\u0631\u0641\u0636 \u0637\u0644\u0628\u0643";
        var message = approve
            ? $"\u0627\u0644\u0623\u062f\u0645\u0646 \u0648\u0627\u0641\u0642 \u0639\u0644\u0649 \u0637\u0644\u0628\u0643: {row.Title}"
            : $"\u0627\u0644\u0623\u062f\u0645\u0646 \u0631\u0641\u0636 \u0637\u0644\u0628\u0643: {row.Title}. \u0627\u0644\u0633\u0628\u0628: {row.RejectionReason}";
        await notifications.CreateAsync(row.RequesterId, user.UserId, NotificationKind.ResourceRequest, title, message,
            row.Kind == ChangeKind.Delete ? "#resources" : row.ResourceId.HasValue ? $"#file/{row.ResourceId}" : null, ct);
        return new ChangeReceipt(row.Id, row.Status.ToString(), row.ResourceId);
    }
}
