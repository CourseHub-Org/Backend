using CourseHub.Common;
using CourseHub.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CourseHub.Controllers;

[ApiController]
[Route("api/admin/audit-logs")]
[Authorize(Policy = "AdminOnly")]
public sealed class AuditLogsController(AuditLogQueryService auditLogs) : ApiControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        [FromQuery] string? query = null,
        [FromQuery] string? operation = null,
        [FromQuery] string? role = null,
        [FromQuery] int? statusCode = null,
        [FromQuery] DateTimeOffset? fromUtc = null,
        [FromQuery] DateTimeOffset? toUtc = null,
        CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);
        if (fromUtc.HasValue && toUtc.HasValue && fromUtc >= toUtc)
            return BadRequest("From date must be before to date.");

        return Envelope(await auditLogs.ListAsync(page, pageSize, query, operation, role, statusCode, fromUtc, toUtc, ct));
    }
}
