using CourseHub.BLL.Abstractions;
using CourseHub.BLL.DTOs.Catalog;
using CourseHub.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CourseHub.Controllers;

[Route("api/specializations")]
public sealed class SpecializationsController(ISpecializationService service) : ApiControllerBase
{
    [AllowAnonymous, HttpGet]
    public async Task<IActionResult> List([FromQuery] bool includeInactive = false, CancellationToken ct = default) =>
        Handle(await service.ListAsync(includeInactive && User.IsInRole(Domain.Constants.Roles.Admin), ct), rows => Envelope(rows));

    [Authorize(Policy = "AdminOnly"), HttpPost]
    public async Task<IActionResult> Create(SpecializationRequest request, CancellationToken ct) =>
        Handle(await service.CreateAsync(request, ct), dto => Envelope(dto, StatusCodes.Status201Created));

    [Authorize(Policy = "AdminOnly"), HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, SpecializationRequest request, CancellationToken ct) =>
        Handle(await service.UpdateAsync(id, request, ct), dto => Envelope(dto));

    [Authorize(Policy = "AdminOnly"), HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct) => Handle(await service.DeleteAsync(id, ct));
}
