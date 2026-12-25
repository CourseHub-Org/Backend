using CourseHub.BLL.Abstractions;
using CourseHub.Common;
using CourseHub.DAL;
using CourseHub.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CourseHub.Controllers;

[Route("api/leaderboard")]
public sealed class LeaderboardController(AppDbContext db, ICurrentUser user) : ApiControllerBase
{
    [AllowAnonymous, HttpGet]
    public async Task<IActionResult> List(string scope = "global", int page = 1, CancellationToken ct = default)
    {
        if (scope != "global" && scope != "cohort") return BadRequest();
        var students = db.Users.AsNoTracking().Where(u => u.IsActive && !u.IsBanned &&
            db.UserRoles.Any(ur => ur.UserId == u.Id && db.Roles.Any(r => r.Id == ur.RoleId &&
                (r.Name == Roles.Student || r.Name == Roles.CohortAdmin))));
        if (scope == "cohort")
        {
            if (string.IsNullOrWhiteSpace(user.UserId)) return Unauthorized();
            var me = await db.Users.AsNoTracking().Where(u => u.Id == user.UserId)
                .Select(u => new { u.EnrollmentYear, u.SpecializationId }).SingleOrDefaultAsync(ct);
            if (me?.EnrollmentYear == null || me.SpecializationId == null) return BadRequest();
            students = students.Where(u => u.EnrollmentYear == me.EnrollmentYear && u.SpecializationId == me.SpecializationId);
        }
        var scores = students.Select(u => new
        {
            u.Id, u.FullName, u.AcceptedReportCount,
            Likes = db.ResourceFeedback.Count(f => f.Resource.UploadedById == u.Id && f.UserId != u.Id && f.Liked),
            Reviews = db.ResourceFeedback.Count(f => f.Resource.UploadedById == u.Id && f.UserId != u.Id && f.Review != null && f.Review.Trim() != "")
        });
        page = Math.Max(1, page);
        const int size = 20;
        var total = await scores.CountAsync(ct);
        var rows = await scores.OrderByDescending(s => s.Likes + s.Reviews - 3 * s.AcceptedReportCount)
            .ThenBy(s => s.FullName).ThenBy(s => s.Id).Skip((page - 1) * size).Take(size).ToListAsync(ct);
        var items = rows.Select((s, i) => new { rank = (page - 1) * size + i + 1, s.Id, s.FullName,
            s.Likes, s.Reviews, s.AcceptedReportCount, score = s.Likes + s.Reviews - 3 * s.AcceptedReportCount });
        return Envelope(new { items, page, totalPages = Math.Max(1, (int)Math.Ceiling(total / (double)size)) });
    }
}
