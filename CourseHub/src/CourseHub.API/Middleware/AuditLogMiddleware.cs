using System.Security.Claims;
using CourseHub.DAL;
using CourseHub.Domain.Entities;

namespace CourseHub.Middleware;

public sealed class AuditLogMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, AppDbContext db, ILogger<AuditLogMiddleware> logger)
    {
        if (!IsCriticalMutation(context.Request.Method, context.Request.Path))
        {
            await next(context);
            return;
        }

        try { await next(context); }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unhandled API mutation {Method} {Path} for {TraceId}.",
                context.Request.Method, context.Request.Path, context.TraceIdentifier);
            await WriteAuditAsync(context, db, logger, StatusCodes.Status500InternalServerError,
                GetFailureTag(ex));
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
        ILogger<AuditLogMiddleware> logger, int statusCode, string? failureTag = null)
    {
        if (!context.Request.Path.StartsWithSegments("/api") ||
            context.User.Identity?.IsAuthenticated != true ||
            !IsCriticalMutation(context.Request.Method, context.Request.Path)) return;

        var actorId = context.User.FindFirstValue("sub") ?? context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(actorId)) return;

        var roles = context.User.FindAll("role").Select(c => c.Value).ToArray();
        if (roles.Length == 0) roles = context.User.FindAll(ClaimTypes.Role).Select(c => c.Value).ToArray();
        var actorName = context.User.FindFirstValue("name") ?? context.User.Identity.Name ?? actorId;
        var actorRole = string.Join(",", roles);
        var requestPath = context.Request.Path.Value ?? "/api";
        if (!string.IsNullOrWhiteSpace(failureTag))
            requestPath = $"{requestPath} [failure:{failureTag}]";

        var entry = new AuditLog
        {
            ActorId = actorId,
            ActorName = actorName[..Math.Min(150, actorName.Length)],
            ActorRole = actorRole[..Math.Min(50, actorRole.Length)],
            HttpMethod = context.Request.Method,
            Path = requestPath.Length > 500 ? requestPath[..500] : requestPath,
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

    // Store only a safe exception identifier in the admin audit table. Never store
    // exception messages, request bodies, SQL text, or user supplied content there.
    private static string GetFailureTag(Exception exception)
    {
        var root = exception;
        while (root.InnerException is not null) root = root.InnerException;

        var type = root.GetType().Name;
        var number = root.GetType().GetProperty("Number")?.GetValue(root);
        return number is int code ? $"{type}#{code}" : type;
    }

    private static bool IsCriticalMutation(string method, PathString path)
    {
        var route = path.Value ?? string.Empty;
        if (method.Equals("POST", StringComparison.OrdinalIgnoreCase))
            return route.Equals("/api/resources", StringComparison.OrdinalIgnoreCase)
                || route.Equals("/api/resources/drive-link", StringComparison.OrdinalIgnoreCase)
                || route.Equals("/api/subjects", StringComparison.OrdinalIgnoreCase);
        if (method.Equals("PUT", StringComparison.OrdinalIgnoreCase))
            return IsNumericResourceOrSubjectRoute(route)
                || (route.StartsWith("/api/admin/students/", StringComparison.OrdinalIgnoreCase)
                    && route.EndsWith("/ban", StringComparison.OrdinalIgnoreCase));
        if (method.Equals("DELETE", StringComparison.OrdinalIgnoreCase))
            return IsNumericResourceOrSubjectRoute(route)
                || (route.StartsWith("/api/admin/students/", StringComparison.OrdinalIgnoreCase)
                    && Guid.TryParse(route["/api/admin/students/".Length..], out _));
        return false;
    }

    private static bool IsNumericResourceOrSubjectRoute(string route)
    {
        const string resources = "/api/resources/";
        const string subjects = "/api/subjects/";
        if (route.StartsWith(resources, StringComparison.OrdinalIgnoreCase))
        {
            var resourceRoute = route[resources.Length..];
            if (int.TryParse(resourceRoute, out _)) return true;
            const string webOnlySuffix = "/web-only";
            return resourceRoute.EndsWith(webOnlySuffix, StringComparison.OrdinalIgnoreCase)
                && int.TryParse(resourceRoute[..^webOnlySuffix.Length], out _);
        }
        return route.StartsWith(subjects, StringComparison.OrdinalIgnoreCase)
            && int.TryParse(route[subjects.Length..], out _);
    }
}
