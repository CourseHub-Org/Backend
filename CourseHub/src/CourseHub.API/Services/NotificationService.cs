using CourseHub.DAL;
using CourseHub.BLL.Abstractions;
using CourseHub.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CourseHub.Services;

public sealed class NotificationService(AppDbContext db, INotificationEmailQueue emailQueue, ILogger<NotificationService> logger)
{
    public async Task<(int RecipientCount, int EmailQueuedCount)> BroadcastReleaseAsync(string audience, string delivery, string title, string message, string? link, CancellationToken ct)
    {
        var recipientRoles = audience switch
        {
            "admins" => new[] { CourseHub.Domain.Constants.Roles.Admin, CourseHub.Domain.Constants.Roles.CohortAdmin },
            "students" => new[] { CourseHub.Domain.Constants.Roles.Student, CourseHub.Domain.Constants.Roles.Graduated },
            _ => new[] { CourseHub.Domain.Constants.Roles.Student, CourseHub.Domain.Constants.Roles.Graduated, CourseHub.Domain.Constants.Roles.Admin, CourseHub.Domain.Constants.Roles.CohortAdmin },
        };
        var recipients = await (from user in db.Users.AsNoTracking()
            join userRole in db.UserRoles on user.Id equals userRole.UserId
            join role in db.Roles on userRole.RoleId equals role.Id
            where recipientRoles.Contains(role.Name!) && user.IsActive && !user.IsBanned
            select new { user.Id, user.Email, user.FullName, user.EmailConfirmed }).Distinct().ToListAsync(ct);
        if (recipients.Count == 0) return (0, 0);

        var sendInApp = delivery is "notification" or "both";
        var sendEmail = delivery is "email" or "both";
        var emailRecipients = recipients.Where(x => x.EmailConfirmed && !string.IsNullOrWhiteSpace(x.Email)).ToArray();
        Notification[] releaseNotifications = sendInApp ? recipients.Select(recipient => new Notification
        {
            RecipientId = recipient.Id,
            Kind = NotificationKind.Release,
            Title = title,
            Message = message,
            Link = link,
            CreatedAtUtc = DateTime.UtcNow
        }).ToArray() : Array.Empty<Notification>();

        if (releaseNotifications.Length > 0)
        {
            db.Notifications.AddRange(releaseNotifications);
            await db.SaveChangesAsync(ct);
        }

        if (sendEmail)
        {
            if (sendInApp)
            {
                var confirmedIds = emailRecipients.Select(x => x.Id).ToHashSet(StringComparer.Ordinal);
                foreach (var notification in releaseNotifications.Where(x => confirmedIds.Contains(x.RecipientId)))
                    emailQueue.Enqueue(notification.Id);
            }
            else
            {
                foreach (var recipient in emailRecipients)
                    emailQueue.EnqueueEmail(recipient.Email!, recipient.FullName, title, message, link);
            }
        }

        return (sendInApp ? recipients.Count : emailRecipients.Length, sendEmail ? emailRecipients.Length : 0);
    }

    public sealed record TargetedSendResult(bool Found, bool Active, bool EmailConfirmed, int RecipientCount, int EmailQueuedCount, string? RecipientName);

    public async Task<TargetedSendResult> SendToEmailAsync(string email, string delivery, string title, string message, string? link, CancellationToken ct)
    {
        var normalized = email.Trim().ToUpperInvariant();
        var user = await db.Users.AsNoTracking()
            .Where(x => x.NormalizedEmail == normalized)
            .Select(x => new { x.Id, x.Email, x.FullName, x.EmailConfirmed, x.IsActive, x.IsBanned })
            .SingleOrDefaultAsync(ct);
        if (user is null) return new(false, false, false, 0, 0, null);
        if (!user.IsActive || user.IsBanned) return new(true, false, user.EmailConfirmed, 0, 0, user.FullName);

        var sendInApp = delivery is "notification" or "both";
        var sendEmail = delivery is "email" or "both";
        var canEmail = sendEmail && user.EmailConfirmed && !string.IsNullOrWhiteSpace(user.Email);

        if (delivery == "email" && !canEmail)
            return new(true, true, user.EmailConfirmed, 0, 0, user.FullName);

        Notification? notification = null;
        if (sendInApp)
        {
            notification = new Notification
            {
                RecipientId = user.Id,
                Kind = NotificationKind.Release,
                Title = title,
                Message = message,
                Link = link,
                CreatedAtUtc = DateTime.UtcNow
            };
            db.Notifications.Add(notification);
            await db.SaveChangesAsync(ct);
        }

        if (canEmail)
        {
            if (notification is not null) emailQueue.Enqueue(notification.Id);
            else emailQueue.EnqueueEmail(user.Email!, user.FullName, title, message, link);
        }

        return new(true, true, user.EmailConfirmed, sendInApp ? 1 : (canEmail ? 1 : 0), canEmail ? 1 : 0, user.FullName);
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
            var now = DateTimeOffset.UtcNow;
            recipients.AddRange(cohorts.Where(cohort => assignments.Any(assignment =>
            {
                var level = CourseHub.Domain.Helpers.AcademicLevelHelper.GetLevel(cohort.EnrollmentYear, now);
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
