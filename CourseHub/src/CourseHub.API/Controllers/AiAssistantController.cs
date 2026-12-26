using System.ComponentModel.DataAnnotations;
using CourseHub.BLL.Results;
using CourseHub.Common;
using CourseHub.Domain.Constants;
using CourseHub.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CourseHub.Controllers;

[Route("api/ai-assistant")]
[Authorize(Roles = Roles.Student + "," + Roles.Admin + "," + Roles.CohortAdmin)]
[EnableRateLimiting("ai-assistant")]
public sealed class AiAssistantController(GeminiAiService service, IConfiguration configuration, ILogger<AiAssistantController> logger) : ApiControllerBase
{
    private const int MaxRequestSizeBytes = 11 * 1024 * 1024;
    private int MaxFileSizeBytes => Math.Clamp(configuration.GetValue("AiAssistant:MaxFileSizeBytes", 10 * 1024 * 1024), 1024 * 1024, 10 * 1024 * 1024);

    [HttpPost("analyze"), Consumes("multipart/form-data")]
    [RequestSizeLimit(MaxRequestSizeBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxRequestSizeBytes)]
    public async Task<IActionResult> Analyze([FromForm] AnalyzeForm form, CancellationToken ct)
    {
        if (form.File is null || form.File.Length == 0)
            return BadRequest(new ApiResponse<object>(false, null,
                new ApiError("file_required", "ارفع ملف الأول."), HttpContext.TraceIdentifier));
        if (form.File.Length > MaxFileSizeBytes)
        {
            logger.LogInformation("AI request rejected for user {UserId} at {TimestampUtc}; reason {Reason}.",
                User.FindFirst("sub")?.Value ?? "unknown", DateTimeOffset.UtcNow, "file_too_large");
            return StatusCode(StatusCodes.Status413PayloadTooLarge, new ApiResponse<object>(false, null,
                new ApiError("file_too_large", "الحد الأقصى لحجم الملف 10 ميجابايت."), HttpContext.TraceIdentifier));
        }

        await using var input = form.File.OpenReadStream();
        await using var buffer = new MemoryStream((int)form.File.Length);
        await input.CopyToAsync(buffer, ct);
        var result = await service.AnalyzeAsync(buffer.ToArray(), form.File.FileName, form.Prompt, form.ActionType!.Value, form.Model,
            User.FindFirst("sub")?.Value ?? User.Identity?.Name ?? "unknown", ct);
        return Handle(result, answer => Envelope(answer));
    }

    public sealed class AnalyzeForm
    {
        [Required]
        public IFormFile? File { get; set; }

        [StringLength(500)]
        public string? Prompt { get; set; }

        [Required]
        public AiActionType? ActionType { get; set; }

        [StringLength(100)]
        public string? Model { get; set; }
    }
}
