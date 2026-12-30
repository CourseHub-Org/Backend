using CourseHub.BLL.Abstractions;
using CourseHub.BLL.DTOs.Auth;
using CourseHub.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CourseHub.Controllers;

[ApiController]
[Route("api/admin")]
[Authorize(Policy = "CohortManagement")]
public sealed class AdminController(IAdminService service) : ApiControllerBase
{
    [HttpPost("cohort-admins"), Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> CreateCohortAdmin(CreateCohortAdminRequest request, CancellationToken ct) =>
        Handle(await service.CreateCohortAdminAsync(request, ct), user => Envelope(user, StatusCodes.Status201Created));

    [HttpPost("cohort-admins/promote"), Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> PromoteStudentToCohortAdmin(PromoteCohortAdminRequest request, CancellationToken ct) =>
        Handle(await service.PromoteStudentToCohortAdminAsync(request, ct), user => Envelope(user));

    [HttpGet("cohort-admins"), Authorize(Policy = "CohortManagement")]
    public async Task<IActionResult> CohortAdmins(CancellationToken ct) =>
        Handle(await service.ListCohortAdminsAsync(ct), admins => Envelope(admins));

    [HttpPost("cohort-admins/{adminId}/demote"), Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> DemoteCohortAdmin(string adminId, CancellationToken ct) =>
        Handle(await service.DemoteCohortAdminAsync(adminId, ct));

    [HttpPost("cohort-admins/{adminId}/promote-super"), Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> PromoteCohortAdminToSystemAdmin(string adminId, CancellationToken ct) =>
        Handle(await service.PromoteCohortAdminToSystemAdminAsync(adminId, ct));

    [HttpPost("cohort-admins/{adminId}/demote-super"), Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> DemoteSystemAdminToCohortAdmin(string adminId, CancellationToken ct) =>
        Handle(await service.DemoteSystemAdminToCohortAdminAsync(adminId, ct));

    [HttpPost("students"), Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> CreateVerifiedStudent(CreateVerifiedStudentRequest request, CancellationToken ct) =>
        Handle(await service.CreateVerifiedStudentAsync(request, ct), student => Envelope(student, StatusCodes.Status201Created));

    [HttpGet("students")]
    public async Task<IActionResult> Students([FromQuery] short? enrollmentYear, CancellationToken ct) =>
        Handle(await service.ListStudentsAsync(enrollmentYear, ct), students => Envelope(students));

    [HttpGet("unverified-accounts"), Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> UnverifiedAccounts(CancellationToken ct) =>
        Handle(await service.ListUnverifiedAccountsAsync(ct), accounts => Envelope(accounts));

    [HttpPost("unverified-accounts/{userId}/verify"), Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> VerifyUnverifiedAccount(string userId, CancellationToken ct) =>
        Handle(await service.VerifyUnverifiedAccountAsync(userId, ct));

    [HttpDelete("unverified-accounts/{userId}"), Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> DeleteUnverifiedAccount(string userId, CancellationToken ct) =>
        Handle(await service.DeleteUnverifiedAccountAsync(userId, ct));

    [HttpGet("blocked-registration-emails"), Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> BlockedRegistrationEmails(CancellationToken ct) =>
        Handle(await service.ListBlockedRegistrationEmailsAsync(ct), emails => Envelope(emails));

    [HttpPost("blocked-registration-emails/release"), Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> ReleaseBlockedRegistrationEmail([FromBody] ReleaseBlockedRegistrationEmailRequest request, CancellationToken ct) =>
        Handle(await service.ReleaseBlockedRegistrationEmailAsync(request.Email, ct));

    [HttpGet("students/{studentId}")]
    public async Task<IActionResult> Student(string studentId, CancellationToken ct) =>
        Handle(await service.GetStudentAsync(studentId, ct), student => Envelope(student));

    [HttpPut("students/{studentId}/active")]
    public async Task<IActionResult> SetStudentActive(string studentId, [FromBody] SetStudentActiveRequest request, CancellationToken ct) =>
        Handle(await service.SetStudentActiveAsync(studentId, request.IsActive, ct));

    [HttpPut("students/{studentId}/ban"), Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> SetStudentBan(string studentId, [FromBody] SetStudentBanRequest request, CancellationToken ct) =>
        Handle(await service.SetStudentBanAsync(studentId, request.IsBanned, request.BanIp, ct));

    [HttpDelete("students/{studentId}"), Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> DeleteStudent(string studentId, CancellationToken ct) =>
        Handle(await service.DeleteStudentAsync(studentId, ct));

    public sealed record SetStudentActiveRequest(bool IsActive);
}
