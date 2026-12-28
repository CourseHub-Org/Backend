using System.Security.Claims;
using CourseHub.DAL;
using CourseHub.Domain.Entities;

namespace CourseHub.Middleware;

public sealed class AuditLogMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, AppDbContext db, ILogger<AuditLogMiddleware> logger)
    {
        try { await next(context); }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unhandled API mutation {Method} {Path} for {TraceId}.",
                context.Request.Method, context.Request.Path, context.TraceIdentifier);
            await WriteAuditAsync(context, db, logger, StatusCodes.Status500InternalServerError);
            throw;
        }

        if (!context.Request.Path.StartsWithSegments("/api") ||
            context.Response.StatusCode < 200 ||
            context.User.Identity?.IsAuthenticated != true ||
            context.Request.Method is not ("POST" or "PUT" or "PATCH" or "DELETE"))
            return;

        await WriteAuditAsync(context, db, logger, context.Response.StatusCode);
    }

    private static async Task WriteAuditAsync(HttpContext context, AppDbContext db,
        ILogger<AuditLogMiddleware> logger, int statusCode)
    {
        if (!context.Request.Path.StartsWithSegments("/api") ||
            context.User.Identity?.IsAuthenticated != true ||
            context.Request.Method is not ("POST" or "PUT" or "PATCH" or "DELETE")) return;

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
            StatusCode = statusCode,
            OccurredAtUtc = DateTime.UtcNow
        };

        try
        {
            db.ChangeTracker.Clear();
            db.AuditLogs.Add(entry);
            await db.SaveChangesAsync(context.RequestAborted);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not persist audit entry for {Method} {Path} by {ActorId}.", entry.HttpMethod, entry.Path, entry.ActorId);
        }
    }
}
