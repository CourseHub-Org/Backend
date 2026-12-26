using CourseHub.DAL;
using CourseHub.Domain.Entities;
using CourseHub.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CourseHub.Controllers;

[ApiController]
[Route("api/analytics")]
public sealed class AnalyticsController(AppDbContext db, TimeProvider clock) : ApiControllerBase
{
    private static TimeZoneInfo GetLocalTimeZone()
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById("Egypt Standard Time"); }
        catch (TimeZoneNotFoundException) { return TimeZoneInfo.FindSystemTimeZoneById("Africa/Cairo"); }
    }

    [AllowAnonymous, HttpPost("visit")]
    public async Task<IActionResult> Visit(VisitRequest request, CancellationToken ct)
    {
        if (request.VisitorId == Guid.Empty) return BadRequest();
        var now = clock.GetUtcNow().UtcDateTime;
        var zone = GetLocalTimeZone();
        var localDate = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone).DateTime);
        var dayStartUtc = TimeZoneInfo.ConvertTimeToUtc(localDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified), zone);
        var visitor = await db.SiteVisitors.SingleOrDefaultAsync(x => x.Id == request.VisitorId, ct);
        if (visitor is null)
        {
            db.SiteVisitors.Add(new SiteVisitor
            {
                Id = request.VisitorId,
                FirstSeenAtUtc = now,
                LastSeenAtUtc = now,
                VisitCount = 1,
            });
        }
        else
        {
            visitor.LastSeenAtUtc = now;
            visitor.VisitCount++;
        }

        var visitorDay = await db.SiteVisitorDays.SingleOrDefaultAsync(x => x.VisitorId == request.VisitorId && x.DayStartUtc == dayStartUtc, ct);
        if (visitorDay is null) db.SiteVisitorDays.Add(new SiteVisitorDay { VisitorId = request.VisitorId, DayStartUtc = dayStartUtc, PageViews = 1 });
        else visitorDay.PageViews++;

        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    public sealed record VisitRequest(Guid VisitorId);
}

[ApiController]
[Route("api/admin/analytics")]
[Authorize(Policy = "AdminOnly")]
public sealed class AdminAnalyticsController(AppDbContext db, TimeProvider clock) : ApiControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get([FromQuery] int days = 14, CancellationToken ct = default)
    {
        days = Math.Clamp(days, 7, 60);
        var zone = GetLocalTimeZone();
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone).DateTime);
        var startLocal = today.AddDays(-(days - 1)).ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        var endLocal = today.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        var startUtc = TimeZoneInfo.ConvertTimeToUtc(startLocal, zone);
        var endUtc = TimeZoneInfo.ConvertTimeToUtc(endLocal, zone);

        var visitors = await db.SiteVisitors.AsNoTracking()
            .Where(x => x.FirstSeenAtUtc < endUtc && x.LastSeenAtUtc >= startUtc)
            .Select(x => new { x.Id, x.FirstSeenAtUtc }).ToListAsync(ct);
        var visitorDays = await db.SiteVisitorDays.AsNoTracking()
            .Where(x => x.DayStartUtc >= startUtc && x.DayStartUtc < endUtc)
            .Select(x => new { x.VisitorId, x.DayStartUtc, x.PageViews }).ToListAsync(ct);
        var newUsers = await db.Users.AsNoTracking()
            .Where(x => x.CreatedAt >= startUtc && x.CreatedAt < endUtc)
            .Select(x => x.CreatedAt).ToListAsync(ct);
        var activeAccounts = await db.Users.AsNoTracking()
            .Where(x => x.LastLoginAtUtc >= startUtc && x.LastLoginAtUtc < endUtc)
            .Select(x => x.LastLoginAtUtc!.Value).ToListAsync(ct);

        var daily = Enumerable.Range(0, days).Select(offset =>
        {
            var date = today.AddDays(offset - (days - 1));
            var dayStartLocal = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
            var nextStartLocal = date.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
            var dayStart = TimeZoneInfo.ConvertTimeToUtc(dayStartLocal, zone);
            var nextStart = TimeZoneInfo.ConvertTimeToUtc(nextStartLocal, zone);
            return new DailyStats(
                date.ToString("yyyy-MM-dd"),
                visitorDays.Count(x => x.DayStartUtc == dayStart),
                visitors.Count(x => x.FirstSeenAtUtc >= dayStart && x.FirstSeenAtUtc < nextStart),
                visitorDays.Where(x => x.DayStartUtc == dayStart).Sum(x => x.PageViews),
                newUsers.Count(x => x >= dayStart && x < nextStart),
                activeAccounts.Count(x => x >= dayStart && x < nextStart));
        }).ToArray();

        var todayStartUtc = TimeZoneInfo.ConvertTimeToUtc(today.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified), zone);
        return Envelope(new AnalyticsSummary(today.ToString("yyyy-MM-dd"), daily,
            visitorDays.Where(x => x.DayStartUtc == todayStartUtc).Select(x => x.VisitorId).Distinct().Count(),
            visitors.Count(x => x.FirstSeenAtUtc >= startUtc && x.FirstSeenAtUtc < endUtc),
            visitorDays.Sum(x => x.PageViews), newUsers.Count, activeAccounts.Count));
    }

    private static TimeZoneInfo GetLocalTimeZone()
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById("Egypt Standard Time"); }
        catch (TimeZoneNotFoundException) { return TimeZoneInfo.FindSystemTimeZoneById("Africa/Cairo"); }
    }

    public sealed record DailyStats(string Date, int Visitors, int NewVisitors, int PageViews, int Registrations, int SignIns);
    public sealed record AnalyticsSummary(string Today, IReadOnlyList<DailyStats> Daily, int Visitors, int NewVisitors, int PageViews, int Registrations, int SignIns);
}
