using System.ComponentModel.DataAnnotations;
using CourseHub.BLL.Abstractions;
using CourseHub.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CourseHub.Controllers;

[Route("api/contact")]
public sealed class ContactController(IEmailSender emailSender) : ApiControllerBase
{
    [AllowAnonymous, EnableRateLimiting("contact"), HttpPost]
    public async Task<IActionResult> Send([FromBody] ContactMessageRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Name) || string.IsNullOrWhiteSpace(request.Subject)
            || string.IsNullOrWhiteSpace(request.Message) || request.Subject.Any(char.IsControl))
            return BadRequest(new ApiResponse<object>(false, null,
                new ApiError("validation_failed", "Complete all fields with valid values."), HttpContext.TraceIdentifier));

        await emailSender.SendContactMessageAsync(
            request.Name.Trim(), request.Email.Trim(), request.Subject.Trim(), request.Message.Trim(), ct);
        return Envelope(new { sent = true });
    }
}

public sealed record ContactMessageRequest(
    [Required, StringLength(120, MinimumLength = 2)] string Name,
    [Required, EmailAddress, StringLength(254)] string Email,
    [Required, StringLength(120, MinimumLength = 3)] string Subject,
    [Required, StringLength(3000, MinimumLength = 5)] string Message);
