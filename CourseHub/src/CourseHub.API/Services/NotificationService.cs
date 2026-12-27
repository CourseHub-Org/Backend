using CourseHub.DAL;
using CourseHub.BLL.Abstractions;
using CourseHub.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CourseHub.Services;

public sealed class NotificationService(AppDbContext db, INotificationEmailQueue emailQueue, ILogger<NotificationService> logger)
{
    public async Task<int> BroadcastReleaseAsync(bool admins, string title, string message, string? link, CancellationToken ct)
    {
        var recipientRoles = admins
            ? new[] { CourseHub.Domain.Constants.Roles.Admin, CourseHub.Domain.Constants.Roles.CohortAdmin }
            : new[] { CourseHub.Domain.Constants.Roles.Student };
        var recipients = await (from user in db.Users.AsNoTracking()
            join userRole in db.UserRoles on user.Id equals userRole.UserId
            join role in db.Roles on userRole.RoleId equals role.Id
            where recipientRoles.Contains(role.Name!) && user.IsActive && !user.IsBanned
            select user.Id).Distinct().ToListAsync(ct);
        if (recipients.Count == 0) return 0;

        var now = DateTime.UtcNow;
        db.Notifications.AddRange(recipients.Select(recipientId => new Notification
        {
            RecipientId = recipientId,
            Kind = NotificationKind.Release,
            Title = title,
            Message = message,
            Link = link,
            CreatedAtUtc = now
        }));
        await db.SaveChangesAsync(ct);
        return recipients.Count;
    }

    public async Task NotifyReviewersAsync(int subjectId, string? actorId, NotificationKind kind,
        string title, string message, string? link, CancellationToken ct)
    {
        var recipients = await (from userRole in db.UserRoles
            join role in db.Roles on userRole.RoleId equals role.Id
            where role.Name == CourseHub.Domain.Constants.Roles.Admin
            select userRole.UserId).ToListAsync(ct);
        var assignments = await db.SubjectSpecializations.Where(x => x.SubjectId == subjectId)
            .Select(x => new { x.SpecializationId, x.Level }).ToListAsync(ct);
        if (assignments.Count > 0)
        {
            var cohortRoleIds = await (from userRole in db.UserRoles
                join role in db.Roles on userRole.RoleId equals role.Id
                where role.Name == CourseHub.Domain.Constants.Roles.CohortAdmin
                select userRole.UserId).ToListAsync(ct);
            var cohorts = await db.Users.AsNoTracking().Where(u => cohortRoleIds.Contains(u.Id) && u.SpecializationId.HasValue && u.EnrollmentYear.HasValue)
                .Select(u => new { u.Id, SpecializationId = u.SpecializationId!.Value, EnrollmentYear = u.EnrollmentYear!.Value })
                .ToListAsync(ct);
            var academicYear = DateTime.UtcNow.Month >= 9 ? DateTime.UtcNow.Year : DateTime.UtcNow.Year - 1;
            recipients.AddRange(cohorts.Where(cohort => assignments.Any(assignment =>
            {
                var level = Math.Clamp(academicYear - cohort.EnrollmentYear + 1, 1, 4);
                return assignment.SpecializationId == cohort.SpecializationId && assignment.Level == level;
            })).Select(cohort => cohort.Id));
        }

        var notifications = recipients.Distinct(StringComparer.Ordinal).Where(id => !string.Equals(id, actorId, StringComparison.Ordinal))
            .Select(id => new Notification
            {
                RecipientId = id, ActorId = actorId, Kind = kind, Title = title, Message = message,
                Link = link, CreatedAtUtc = DateTime.UtcNow
            }).ToArray();
        if (notifications.Length == 0) return;
        db.Notifications.AddRange(notifications);
        try { await db.SaveChangesAsync(ct); }
        catch (Exception ex)
        {
            foreach (var notification in notifications) db.Entry(notification).State = Microsoft.EntityFrameworkCore.EntityState.Detached;
            logger.LogWarning(ex, "Could not notify moderators about subject {SubjectId}", subjectId);
            return;
        }
        foreach (var notification in notifications)
            QueueImportantEmail(notification);
    }

    public async Task CreateAsync(string? recipientId, string? actorId, NotificationKind kind,
        string title, string message, string? link, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(recipientId) || string.Equals(recipientId, actorId, StringComparison.Ordinal)) return;
        var notification = new Notification
        {
            RecipientId = recipientId, ActorId = actorId, Kind = kind, Title = title, Message = message,
            Link = link, CreatedAtUtc = DateTime.UtcNow
        };
        db.Notifications.Add(notification);
        try { await db.SaveChangesAsync(ct); }
        catch (Exception ex)
        {
            db.Entry(notification).State = Microsoft.EntityFrameworkCore.EntityState.Detached;
            logger.LogWarning(ex, "Could not create {Kind} notification for user {UserId}", kind, recipientId);
            return;
        }
        QueueImportantEmail(notification);
    }

    private void QueueImportantEmail(Notification notification)
    {
        if (notification.Kind is not (NotificationKind.ResourceRequest or NotificationKind.ResourceReport)) return;
        emailQueue.Enqueue(notification.Id);
    }
}
