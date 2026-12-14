using CourseHub.BLL.Abstractions;
using CourseHub.BLL.DTOs.Catalog;
using CourseHub.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CourseHub.Controllers;

[Route("api/subjects")]
public sealed class SubjectsController(ISubjectService service) : ApiControllerBase
{
    [AllowAnonymous, HttpGet]
    public async Task<IActionResult> List([FromQuery] byte? level, [FromQuery] byte? semester, [FromQuery] int? specializationId, [FromQuery] bool includeInactive, CancellationToken ct) =>
        Handle(await service.ListAsync(level, semester, specializationId, includeInactive && User.IsInRole(Domain.Constants.Roles.Admin), ct), rows => Envelope(rows));

    [AllowAnonymous, HttpGet("{id:int}")]
    public async Task<IActionResult> Get(int id, CancellationToken ct) =>
        Handle(await service.GetAsync(id, User.IsInRole(Domain.Constants.Roles.Admin), ct), dto => Envelope(dto));

    [Authorize(Policy = "AdminOnly"), HttpPost]
    public async Task<IActionResult> Create(SubjectRequest request, CancellationToken ct) =>
        Handle(await service.CreateAsync(request, ct), dto => { Response.Headers.Location = $"/api/subjects/{dto.Id}"; return Envelope(dto, StatusCodes.Status201Created); });

    [Authorize(Policy = "AdminOnly"), HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, SubjectRequest request, CancellationToken ct) =>
        Handle(await service.UpdateAsync(id, request, ct), dto => Envelope(dto));

    [Authorize(Policy = "AdminOnly"), HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct) =>
        Handle(await service.DeleteAsync(id, ct), outcome => Envelope(outcome));
}
