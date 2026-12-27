using System.Threading.Channels;
using CourseHub.BLL.Abstractions;
using CourseHub.DAL;
using CourseHub.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CourseHub.Services;

public interface INotificationEmailQueue
{
    void Enqueue(int notificationId);
    IAsyncEnumerable<int> ReadAllAsync(CancellationToken cancellationToken);
}

public sealed class NotificationEmailQueue : INotificationEmailQueue
{
    private readonly Channel<int> _channel = Channel.CreateUnbounded<int>(new UnboundedChannelOptions
    {
        SingleReader = true,
        SingleWriter = false
    });

    public void Enqueue(int notificationId)
    {
        if (!_channel.Writer.TryWrite(notificationId))
            throw new InvalidOperationException("The notification email queue is not accepting work.");
    }

    public IAsyncEnumerable<int> ReadAllAsync(CancellationToken cancellationToken) =>
        _channel.Reader.ReadAllAsync(cancellationToken);
}

public sealed class NotificationEmailWorker(
    INotificationEmailQueue queue,
    IServiceScopeFactory scopeFactory,
    ILogger<NotificationEmailWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var notificationId in queue.ReadAllAsync(stoppingToken))
        {
            try
            {
                await SendAsync(notificationId, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Could not send email for notification {NotificationId}", notificationId);
            }
        }
    }

    private async Task SendAsync(int notificationId, CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var emailSender = scope.ServiceProvider.GetRequiredService<IEmailSender>();
        var data = await (from notification in db.Notifications.AsNoTracking()
            join user in db.Users.AsNoTracking() on notification.RecipientId equals user.Id
            where notification.Id == notificationId
            select new
            {
                notification.Kind,
                notification.Title,
                notification.Message,
                notification.Link,
                user.Email,
                user.FullName,
                user.EmailConfirmed,
                user.IsActive,
                user.IsBanned
            }).SingleOrDefaultAsync(ct);

        if (data is null || string.IsNullOrWhiteSpace(data.Email) || !data.IsActive || data.IsBanned)
        {
            logger.LogWarning("Email notification skipped because recipient for notification {NotificationId} has no active deliverable address", notificationId);
            return;
        }
        if (!data.EmailConfirmed)
        {
            logger.LogInformation("Email notification skipped because recipient for notification {NotificationId} has not confirmed their address", notificationId);
            return;
        }

        await emailSender.SendNotificationEmailAsync(data.Email, data.FullName,
            $"[CourseHub] {data.Title}", data.Title, data.Message, data.Link, ct);
        logger.LogInformation("Sent {Kind} email notification for notification {NotificationId}", data.Kind, notificationId);
    }
}
