using CourseHub.BLL.Abstractions;
using CourseHub.BLL.DTOs.Catalog;
using CourseHub.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CourseHub.Controllers;

[Route("api/file-types")]
public sealed class FileTypesController(IFileTypeService service) : ApiControllerBase
{
    [AllowAnonymous, HttpGet]
    public async Task<IActionResult> List(CancellationToken ct) =>
        Handle(await service.ListAsync(ct), rows => Envelope(rows));

    [Authorize(Policy = "AdminOnly"), HttpPost]
    public async Task<IActionResult> Create(FileTypeRequest request, CancellationToken ct) =>
        Handle(await service.CreateAsync(request, ct), dto => Envelope(dto, StatusCodes.Status201Created));

    [Authorize(Policy = "AdminOnly"), HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, FileTypeRequest request, CancellationToken ct) =>
        Handle(await service.UpdateAsync(id, request, ct), dto => Envelope(dto));

    [Authorize(Policy = "AdminOnly"), HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct) =>
        Handle(await service.DeleteAsync(id, ct));
}
