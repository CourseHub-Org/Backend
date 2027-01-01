using CourseHub.DAL;
using CourseHub.Domain.Constants;
using CourseHub.Domain.Entities;
using CourseHub.Domain.Helpers;
using Microsoft.EntityFrameworkCore;

namespace CourseHub.Services;

public sealed record DailyStats(string Date, int Visitors, int NewVisitors, int PageViews, int Registrations, int SignIns);
public sealed record AcademicLevelCount(int Level, bool IsGraduated, int Count);
public sealed record AnalyticsSummary(string Today, IReadOnlyList<DailyStats> Daily, int Visitors, int NewVisitors,
    int PageViews, int Registrations, int SignIns, int RegisteredUsers, int Users, int Admins,
    IReadOnlyList<AcademicLevelCount> AcademicLevels);

public sealed class SiteAnalyticsService(AppDbContext db, TimeProvider clock)
{
    public async Task RecordVisitAsync(Guid visitorId, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var zone = GetLocalTimeZone();
        var localDate = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone).DateTime);
        var dayStartUtc = TimeZoneInfo.ConvertTimeToUtc(localDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified), zone);
        var visitor = await db.SiteVisitors.SingleOrDefaultAsync(x => x.Id == visitorId, ct);
        if (visitor is null)
            db.SiteVisitors.Add(new SiteVisitor { Id = visitorId, FirstSeenAtUtc = now, LastSeenAtUtc = now, VisitCount = 1 });
        else
        {
            visitor.LastSeenAtUtc = now;
            visitor.VisitCount++;
        }

        var visitorDay = await db.SiteVisitorDays.SingleOrDefaultAsync(x => x.VisitorId == visitorId && x.DayStartUtc == dayStartUtc, ct);
        if (visitorDay is null) db.SiteVisitorDays.Add(new SiteVisitorDay { VisitorId = visitorId, DayStartUtc = dayStartUtc, PageViews = 1 });
        else visitorDay.PageViews++;
        await db.SaveChangesAsync(ct);
    }

    public async Task<AnalyticsSummary> GetSummaryAsync(int days, CancellationToken ct)
    {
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
        var newUsers = await db.Users.AsNoTracking().Where(x => x.CreatedAt >= startUtc && x.CreatedAt < endUtc)
            .Select(x => x.CreatedAt).ToListAsync(ct);
        var activeAccounts = await db.Users.AsNoTracking().Where(x => x.LastLoginAtUtc >= startUtc && x.LastLoginAtUtc < endUtc)
            .Select(x => x.LastLoginAtUtc!.Value).ToListAsync(ct);

        var roleIds = await db.Roles.AsNoTracking()
            .Where(x => x.Name == Roles.Admin || x.Name == Roles.CohortAdmin)
            .ToDictionaryAsync(x => x.Name!, x => x.Id, ct);
        var adminRoleIds = new[] { roleIds.GetValueOrDefault(Roles.Admin), roleIds.GetValueOrDefault(Roles.CohortAdmin) }
            .Where(x => !string.IsNullOrEmpty(x)).ToArray();
        var admins = adminRoleIds.Length == 0 ? 0 : await db.Users.AsNoTracking()
            .CountAsync(user => db.UserRoles.Any(role => role.UserId == user.Id && adminRoleIds.Contains(role.RoleId)), ct);
        var users = await db.Users.AsNoTracking()
            .CountAsync(user => !db.UserRoles.Any(role => role.UserId == user.Id && adminRoleIds.Contains(role.RoleId)), ct);
        var enrollmentCounts = await db.Users.AsNoTracking().Where(user => user.EnrollmentYear.HasValue &&
                !db.UserRoles.Any(role => role.UserId == user.Id && adminRoleIds.Contains(role.RoleId)))
            .GroupBy(user => user.EnrollmentYear!.Value)
            .Select(group => new { Year = group.Key, Count = group.Count() }).ToListAsync(ct);
        var localNow = TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone);
        var academicLevels = enrollmentCounts
            .Select(entry => new { Standing = AcademicLevelHelper.Calculate(entry.Year, localNow), entry.Count })
            .GroupBy(entry => new { entry.Standing.Level, entry.Standing.IsGraduated })
            .Select(group => new AcademicLevelCount(group.Key.Level, group.Key.IsGraduated, group.Sum(entry => entry.Count)))
            .OrderBy(entry => entry.IsGraduated).ThenBy(entry => entry.Level).ToArray();

        var daily = Enumerable.Range(0, days).Select(offset =>
        {
            var date = today.AddDays(offset - (days - 1));
            var dayStartLocal = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
            var nextStartLocal = date.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
            var dayStart = TimeZoneInfo.ConvertTimeToUtc(dayStartLocal, zone);
            var nextStart = TimeZoneInfo.ConvertTimeToUtc(nextStartLocal, zone);
            return new DailyStats(date.ToString("yyyy-MM-dd"),
                visitorDays.Count(x => x.DayStartUtc == dayStart),
                visitors.Count(x => x.FirstSeenAtUtc >= dayStart && x.FirstSeenAtUtc < nextStart),
                visitorDays.Where(x => x.DayStartUtc == dayStart).Sum(x => x.PageViews),
                newUsers.Count(x => x >= dayStart && x < nextStart),
                activeAccounts.Count(x => x >= dayStart && x < nextStart));
        }).ToArray();

        var todayStartUtc = TimeZoneInfo.ConvertTimeToUtc(today.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified), zone);
        return new AnalyticsSummary(today.ToString("yyyy-MM-dd"), daily,
            visitorDays.Where(x => x.DayStartUtc == todayStartUtc).Select(x => x.VisitorId).Distinct().Count(),
            visitors.Count(x => x.FirstSeenAtUtc >= startUtc && x.FirstSeenAtUtc < endUtc),
            visitorDays.Sum(x => x.PageViews), newUsers.Count, activeAccounts.Count, users + admins, users, admins, academicLevels);
    }

    private static TimeZoneInfo GetLocalTimeZone()
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById("Egypt Standard Time"); }
        catch (TimeZoneNotFoundException) { return TimeZoneInfo.FindSystemTimeZoneById("Africa/Cairo"); }
    }
}
