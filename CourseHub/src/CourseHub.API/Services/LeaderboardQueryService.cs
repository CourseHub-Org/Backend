using CourseHub.DAL;
using CourseHub.Domain.Constants;
using Microsoft.EntityFrameworkCore;

namespace CourseHub.Services;

public sealed record LeaderboardItem(int Rank, string Id, string FullName, int Likes, int Reviews,
    int AcceptedReportCount, int Score);

public sealed class LeaderboardQueryService(AppDbContext db)
{
    public async Task<IReadOnlyList<LeaderboardItem>?> ListAsync(bool cohort, string? userId, CancellationToken ct)
    {
        var students = db.Users.AsNoTracking().Where(u => u.EmailConfirmed && u.IsActive && !u.IsBanned &&
            db.UserRoles.Any(ur => ur.UserId == u.Id && db.Roles.Any(r => r.Id == ur.RoleId &&
                (r.Name == Roles.Student || r.Name == Roles.Graduated || r.Name == Roles.CohortAdmin || r.Name == Roles.Admin))));
        if (cohort)
        {
            var me = await db.Users.AsNoTracking().Where(u => u.Id == userId)
                .Select(u => new { u.EnrollmentYear, u.SpecializationId }).SingleOrDefaultAsync(ct);
            if (me?.EnrollmentYear == null || me.SpecializationId == null) return null;
            students = students.Where(u => u.EnrollmentYear == me.EnrollmentYear && u.SpecializationId == me.SpecializationId);
        }

        var scores = students.Select(u => new
        {
            u.Id, u.FullName, u.AcceptedReportCount,
            Likes = db.ResourceFeedback.Count(f => f.Resource.UploadedById == u.Id && f.UserId != u.Id && f.Liked),
            Reviews = db.ResourceFeedback.Count(f => f.Resource.UploadedById == u.Id && f.UserId != u.Id && f.Review != null && f.Review.Trim() != "")
        });
        var rows = await scores.OrderByDescending(s => s.Likes + s.Reviews - 3 * s.AcceptedReportCount)
            .ThenBy(s => s.FullName).ThenBy(s => s.Id).Take(10).ToListAsync(ct);
        return rows.Select((s, i) => new LeaderboardItem(i + 1, s.Id, s.FullName, s.Likes, s.Reviews,
            s.AcceptedReportCount, s.Likes + s.Reviews - 3 * s.AcceptedReportCount)).ToArray();
    }
}
