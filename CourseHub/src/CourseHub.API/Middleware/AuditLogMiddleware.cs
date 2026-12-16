using System.Security.Claims;
using CourseHub.DAL;
using CourseHub.Domain.Entities;

namespace CourseHub.Middleware;

public sealed class AuditLogMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, AppDbContext db, ILogger<AuditLogMiddleware> logger)
    {
        await next(context);

        if (!context.Request.Path.StartsWithSegments("/api") ||
            context.Response.StatusCode is < 200 or >= 300 ||
            context.User.Identity?.IsAuthenticated != true ||
            context.Request.Method is not ("POST" or "PUT" or "PATCH" or "DELETE"))
            return;

        var actorId = context.User.FindFirstValue("sub") ?? context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(actorId)) return;

        var roles = context.User.FindAll("role").Select(c => c.Value).ToArray();
        if (roles.Length == 0) roles = context.User.FindAll(ClaimTypes.Role).Select(c => c.Value).ToArray();
        var actorName = context.User.FindFirstValue("name") ?? context.User.Identity.Name ?? actorId;
        var actorRole = string.Join(",", roles);
        var entry = new AuditLog
        {
            ActorId = actorId,
            ActorName = actorName[..Math.Min(150, actorName.Length)],
            ActorRole = actorRole[..Math.Min(50, actorRole.Length)],
            HttpMethod = context.Request.Method,
            Path = context.Request.Path.Value is { Length: > 500 } path ? path[..500] : context.Request.Path.Value ?? "/api",
            StatusCode = context.Response.StatusCode,
            OccurredAtUtc = DateTime.UtcNow
        };

        try
        {
            db.AuditLogs.Add(entry);
            await db.SaveChangesAsync(context.RequestAborted);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not persist audit entry for {Method} {Path} by {ActorId}.", entry.HttpMethod, entry.Path, entry.ActorId);
        }
    }
}
