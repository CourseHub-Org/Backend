using CourseHub.Common;
using CourseHub.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CourseHub.Controllers;

[ApiController]
[Route("api/analytics")]
public sealed class AnalyticsController(SiteAnalyticsService analytics) : ApiControllerBase
{
    [AllowAnonymous, HttpPost("visit")]
    public async Task<IActionResult> Visit(VisitRequest request, CancellationToken ct)
    {
        if (request.VisitorId == Guid.Empty) return BadRequest();
        await analytics.RecordVisitAsync(request.VisitorId, ct);
        return NoContent();
    }

    public sealed record VisitRequest(Guid VisitorId);
}

[ApiController]
[Route("api/admin/analytics")]
[Authorize(Policy = "AdminOnly")]
public sealed class AdminAnalyticsController(SiteAnalyticsService analytics) : ApiControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get([FromQuery] int days = 14, CancellationToken ct = default)
    {
        days = Math.Clamp(days, 7, 60);
        return Envelope(await analytics.GetSummaryAsync(days, ct));
    }
}
