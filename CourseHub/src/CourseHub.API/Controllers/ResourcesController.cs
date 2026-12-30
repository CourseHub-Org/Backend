using CourseHub.BLL.Abstractions;
using CourseHub.BLL.DTOs.Resources;
using CourseHub.Common;
using CourseHub.Domain.Enums;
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
    public async Task<IActionResult> Search([FromQuery] string? query, [FromQuery] string? order = "desc", [FromQuery] int? subjectId = null, [FromQuery] ResourceCategory? category = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default) =>
        Handle(await service.SearchAsync(query, order, subjectId, category, page, pageSize, User.IsInRole(Domain.Constants.Roles.Admin), ct), rows => Envelope(rows));

    [AllowAnonymous, HttpGet("{id:int}")]
    public async Task<IActionResult> Get(int id, CancellationToken ct) =>
        Handle(await service.GetAsync(id, User.IsInRole(Domain.Constants.Roles.Admin), ct), dto => Envelope(dto));

    [Authorize(Roles = Domain.Constants.Roles.Student + "," + Domain.Constants.Roles.Admin + "," + Domain.Constants.Roles.CohortAdmin), EnableRateLimiting("upload"), HttpPost("drive-link")]
    public async Task<IActionResult> AddDriveLink([FromBody] DriveLinkUpload request, CancellationToken ct) =>
        Handle(await changes.DriveAsync(request, ct), dto => Envelope(dto, dto.Status == "Approved" ? StatusCodes.Status201Created : StatusCodes.Status202Accepted));

    [Authorize(Roles = Domain.Constants.Roles.Student + "," + Domain.Constants.Roles.Admin + "," + Domain.Constants.Roles.CohortAdmin), EnableRateLimiting("upload"), HttpPost, RequestSizeLimit(Domain.Constants.Limits.MaxUploadRequestSizeBytes), Consumes("multipart/form-data")]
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

    [Authorize(Roles = Domain.Constants.Roles.Admin), HttpPut("{id:int}/web-only")]
    public async Task<IActionResult> SetWebOnly(int id, [FromBody] ResourceWebOnlyUpdate request, CancellationToken ct) =>
        Handle(await service.SetWebOnlyAsync(id, request.IsWebOnly, ct), dto => Envelope(dto));

    public sealed class UploadForm
    {
        public string Title { get; set; } = string.Empty;
        public string? Description { get; set; }
        public ResourceCategory Category { get; set; }
        public short? AcademicYear { get; set; }
        public int SubjectId { get; set; }
        public int? ParentResourceId { get; set; }
        public IFormFile? File { get; set; }
    }
}

