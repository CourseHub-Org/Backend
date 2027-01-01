using CourseHub.BLL.Abstractions;
using CourseHub.BLL.DTOs.Resources;
using CourseHub.Common;
using CourseHub.Domain.Constants;
using CourseHub.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CourseHub.Controllers;

[Route("api/resources")]
public sealed class ResourcesController(IResourceService service, ResourceChangeQueue changes) : ApiControllerBase
{
    [AllowAnonymous, HttpGet("{id:int}/related")]
    public async Task<IActionResult> Related(int id, CancellationToken ct) =>
        Handle(await service.ListRelatedAsync(id, User.IsInRole(Domain.Constants.Roles.Admin), ct), rows => Envelope(rows));
    [AllowAnonymous, HttpGet("subject/{subjectId:int}")]
    public async Task<IActionResult> BySubject(int subjectId, [FromQuery] string? order = "desc", [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default) =>
        Handle(await service.ListBySubjectAsync(subjectId, order, page, pageSize, User.IsInRole(Domain.Constants.Roles.Admin), ct), rows => Envelope(rows));

    [AllowAnonymous, HttpGet("search")]
    public async Task<IActionResult> Search([FromQuery] string? query, [FromQuery] string? order = "desc", [FromQuery] int? subjectId = null, [FromQuery] string? category = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default) =>
        Handle(await service.SearchAsync(query, order, subjectId, category, page, pageSize, User.IsInRole(Roles.Admin), ct), rows => Envelope(rows));

    [AllowAnonymous, HttpGet("{id:int}")]
    public async Task<IActionResult> Get(int id, CancellationToken ct) =>
        Handle(await service.GetAsync(id, User.IsInRole(Roles.Admin), ct), dto => Envelope(dto));

    [Authorize(Roles = Roles.UploaderRoles), EnableRateLimiting("upload"), HttpPost("drive-link")]
    public async Task<IActionResult> AddDriveLink([FromBody] DriveLinkUpload request, CancellationToken ct) =>
        Handle(await changes.DriveAsync(request, ct), dto => Envelope(dto, dto.Status == "Approved" ? StatusCodes.Status201Created : StatusCodes.Status202Accepted));

    [Authorize(Roles = Roles.UploaderRoles), EnableRateLimiting("upload"), HttpPost, RequestSizeLimit(Limits.MaxUploadRequestSizeBytes), Consumes("multipart/form-data")]
    public async Task<IActionResult> Upload([FromForm] UploadForm form, CancellationToken ct)
    {
        var file = form.File;
        await using var stream = file?.OpenReadStream() ?? Stream.Null;
        var request = new ResourceUpload(form.Title, form.Description, form.Category, form.AcademicYear, form.SubjectId,
            stream, file?.FileName ?? string.Empty, file?.ContentType ?? string.Empty, file?.Length ?? 0, form.ParentResourceId);
        return Handle(await changes.UploadAsync(request, ct), dto => Envelope(dto, dto.Status == "Approved" ? StatusCodes.Status201Created : StatusCodes.Status202Accepted));
    }

    [AllowAnonymous, HttpGet("{id:int}/download")]
    public async Task<IActionResult> Download(int id, [FromQuery] bool inline = false, CancellationToken ct = default) =>
        Handle(await service.DownloadAsync(id, User.IsInRole(Domain.Constants.Roles.Admin), ct, inline), download =>
        {
            var canDisplayInline = inline && (string.Equals(download.ContentType, "application/pdf", StringComparison.OrdinalIgnoreCase)
                || download.ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase));
            if (canDisplayInline) Response.Headers.ContentDisposition = $"inline; filename*=UTF-8''{Uri.EscapeDataString(download.FileName)}";
            return File(download.Content, download.ContentType, canDisplayInline ? null : download.FileName, enableRangeProcessing: true);
        });

    [Authorize, HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct) =>
        Handle(await changes.DeleteAsync(id, ct), dto => Envelope(dto,
            dto.Status == "Approved" ? StatusCodes.Status200OK : StatusCodes.Status202Accepted));

    [Authorize, HttpPut("{id:int}")]
    public async Task<IActionResult> UpdateMetadata(int id, [FromBody] ResourceMetadataUpdate request, CancellationToken ct) =>
        Handle(await service.UpdateMetadataAsync(id, request, ct), dto => Envelope(dto));

    [Authorize(Roles = Roles.UploaderRoles), EnableRateLimiting("upload"), HttpPut("{id:int}/file"), RequestSizeLimit(Limits.MaxUploadRequestSizeBytes), Consumes("multipart/form-data")]
    public async Task<IActionResult> ReplaceFile(int id, [FromForm] ReplaceFileForm form, CancellationToken ct)
    {
        var file = form.File;
        await using var stream = file?.OpenReadStream() ?? Stream.Null;
        return Handle(
            await changes.ReplaceFileAsync(id, stream, file?.FileName ?? string.Empty, file?.ContentType ?? string.Empty, file?.Length ?? 0, ct),
            dto => Envelope(dto, dto.Status == "Approved" ? StatusCodes.Status200OK : StatusCodes.Status202Accepted));
    }

    [Authorize(Roles = Roles.Admin), HttpPut("{id:int}/web-only")]
    public async Task<IActionResult> SetWebOnly(int id, [FromBody] ResourceWebOnlyUpdate request, CancellationToken ct) =>
        Handle(await service.SetWebOnlyAsync(id, request.IsWebOnly, ct), dto => Envelope(dto));

    public sealed class ReplaceFileForm
    {
        public IFormFile? File { get; set; }
    }

    public sealed class UploadForm
    {
        public string Title { get; set; } = string.Empty;
        public string? Description { get; set; }
        public string Category { get; set; } = string.Empty;
        public short? AcademicYear { get; set; }
        public int SubjectId { get; set; }
        public int? ParentResourceId { get; set; }
        public IFormFile? File { get; set; }
    }
}

