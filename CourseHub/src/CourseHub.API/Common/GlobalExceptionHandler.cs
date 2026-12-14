using System.Text.Json;
using CourseHub.BLL.Results;
using Microsoft.AspNetCore.Diagnostics;
using Serilog;

namespace CourseHub.Common;

public sealed class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken cancellationToken)
    {
        var traceId = context.TraceIdentifier;
        logger.LogError(exception, "Unhandled exception for request {TraceId}", traceId);
        var oversized = exception is BadHttpRequestException badRequest && badRequest.StatusCode == StatusCodes.Status413PayloadTooLarge;
        context.Response.StatusCode = oversized ? StatusCodes.Status413PayloadTooLarge : StatusCodes.Status500InternalServerError;
        context.Response.ContentType = "application/json";
        var body = new ApiResponse<object>(false, null, oversized ? new ApiError(ErrorCodes.FileTooLarge, "The request exceeds the allowed size.") : new ApiError(ErrorCodes.InternalError, "An unexpected error occurred."), traceId);
        await JsonSerializer.SerializeAsync(context.Response.Body, body, cancellationToken: cancellationToken);
        return true;
    }
}

