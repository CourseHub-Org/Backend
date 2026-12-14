using CourseHub.BLL.Abstractions;
using CourseHub.BLL.Abstractions.Repositories;
using CourseHub.BLL.DTOs.Catalog;
using CourseHub.BLL.Results;
using CourseHub.Domain.Entities;

namespace CourseHub.BLL.Services;

public sealed class SpecializationService(IUnitOfWork work) : ISpecializationService
{
    public async Task<Result<IReadOnlyList<SpecializationDto>>> ListAsync(bool includeInactive, CancellationToken ct) =>
        (await work.Specializations.ListAsync(includeInactive, ct)).Select(Map).ToArray();

    public async Task<Result<SpecializationDto>> CreateAsync(SpecializationRequest request, CancellationToken ct)
    {
        var invalid = Validate(request.Name, request.Code, request.Description);
        if (invalid is not null) return invalid;
        var code = request.Code.Trim().ToUpperInvariant();
        if (await work.Specializations.CodeExistsAsync(code, null, ct)) return Error.Conflict(ErrorCodes.SpecializationCodeTaken, "A specialization with this code already exists.");
        var entity = new Specialization { Name = request.Name.Trim(), Code = code, Description = request.Description?.Trim(), IsActive = request.IsActive };
        await work.Specializations.AddAsync(entity, ct);
        try { await work.SaveChangesAsync(ct); }
        catch (UniqueConstraintViolationException) { return Error.Conflict(ErrorCodes.SpecializationCodeTaken, "A specialization with this code already exists."); }
        return Map(entity);
    }

    public async Task<Result<SpecializationDto>> UpdateAsync(int id, SpecializationRequest request, CancellationToken ct)
    {
        var invalid = Validate(request.Name, request.Code, request.Description);
        if (invalid is not null) return invalid;
        var entity = await work.Specializations.GetByIdAsync(id, ct);
        if (entity is null) return Error.NotFound(ErrorCodes.SpecializationNotFound, "The specialization was not found.");
        var code = request.Code.Trim().ToUpperInvariant();
        if (await work.Specializations.CodeExistsAsync(code, id, ct)) return Error.Conflict(ErrorCodes.SpecializationCodeTaken, "A specialization with this code already exists.");
        entity.Name = request.Name.Trim(); entity.Code = code; entity.Description = request.Description?.Trim(); entity.IsActive = request.IsActive;
        try { await work.SaveChangesAsync(ct); }
        catch (UniqueConstraintViolationException) { return Error.Conflict(ErrorCodes.SpecializationCodeTaken, "A specialization with this code already exists."); }
        return Map(entity);
    }

    public async Task<Result> DeleteAsync(int id, CancellationToken ct)
    {
        var entity = await work.Specializations.GetByIdAsync(id, ct);
        if (entity is null) return Error.NotFound(ErrorCodes.SpecializationNotFound, "The specialization was not found.");
        if (await work.Specializations.IsInUseAsync(id, ct)) return Error.Conflict(ErrorCodes.SpecializationInUse, "This specialization is in use; deactivate it instead (PUT isActive=false).");
        work.Specializations.Remove(entity);
        await work.SaveChangesAsync(ct);
        return Result.Success();
    }

    private static Error? Validate(string name, string code, string? description)
    {
        var details = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 150) details["name"] = ["Name is required and must not exceed 150 characters."];
        if (string.IsNullOrWhiteSpace(code) || code.Trim().Length > 20) details["code"] = ["Code is required and must not exceed 20 characters."];
        if (description?.Length > 1000) details["description"] = ["Description must not exceed 1000 characters."];
        return details.Count == 0 ? null : Error.Validation(details);
    }

    private static SpecializationDto Map(Specialization x) => new(x.Id, x.Name, x.Code, x.Description, x.IsActive);
}

public sealed class SubjectService(IUnitOfWork work) : ISubjectService
{
    public async Task<Result<IReadOnlyList<SubjectDto>>> ListAsync(byte? level, byte? semester, int? specializationId, bool includeInactive, CancellationToken ct)
    {
        var rows = await work.Subjects.ListAsync(new SubjectFilter(level, semester, specializationId, includeInactive), ct);
        var filtered = rows.Select(x => Map(x, level, semester, specializationId)).ToArray();
        return filtered;
    }

    public async Task<Result<SubjectDto>> GetAsync(int id, bool isAdmin, CancellationToken ct)
    {
        var x = await work.Subjects.GetWithSpecializationsAsync(id, false, ct);
        if (x is null || (!x.IsActive && !isAdmin)) return Error.NotFound(ErrorCodes.SubjectNotFound, "The subject was not found.");
        return Map(x);
    }

    public async Task<Result<SubjectDto>> CreateAsync(SubjectRequest request, CancellationToken ct)
    {
        var invalid = Validate(request);
        if (invalid is not null) return invalid;
        var code = request.Code.Trim().ToUpperInvariant();
        if (await work.Subjects.CodeExistsAsync(code, null, ct)) return Error.Conflict(ErrorCodes.SubjectCodeTaken, "A subject with this code already exists.");
        var links = await ResolveLinks(request.Specializations, ct);
        if (links.Error is not null) return links.Error;
        var entity = new Subject { Code = code, Name = request.Name.Trim(), Description = request.Description?.Trim(), IsActive = request.IsActive, SubjectSpecializations = links.Items! };
        await work.Subjects.AddAsync(entity, ct);
        try { await work.SaveChangesAsync(ct); }
        catch (UniqueConstraintViolationException) { return Error.Conflict(ErrorCodes.SubjectCodeTaken, "A subject with this code already exists."); }
        return Map(entity);
    }

    public async Task<Result<SubjectDto>> UpdateAsync(int id, SubjectRequest request, CancellationToken ct)
    {
        var invalid = Validate(request);
        if (invalid is not null) return invalid;
        var entity = await work.Subjects.GetWithSpecializationsAsync(id, true, ct);
        if (entity is null) return Error.NotFound(ErrorCodes.SubjectNotFound, "The subject was not found.");
        var code = request.Code.Trim().ToUpperInvariant();
        if (await work.Subjects.CodeExistsAsync(code, id, ct)) return Error.Conflict(ErrorCodes.SubjectCodeTaken, "A subject with this code already exists.");
        var links = await ResolveLinks(request.Specializations, ct);
        if (links.Error is not null) return links.Error;
        entity.Code = code; entity.Name = request.Name.Trim(); entity.Description = request.Description?.Trim(); entity.IsActive = request.IsActive;
        var desired = links.Items!.ToDictionary(x => x.SpecializationId);
        foreach (var existing in entity.SubjectSpecializations.ToArray())
        {
            if (!desired.TryGetValue(existing.SpecializationId, out var wanted)) entity.SubjectSpecializations.Remove(existing);
            else { existing.Level = wanted.Level; existing.Semester = wanted.Semester; desired.Remove(existing.SpecializationId); }
        }
        foreach (var added in desired.Values) entity.SubjectSpecializations.Add(added);
        try { await work.SaveChangesAsync(ct); }
        catch (UniqueConstraintViolationException) { return Error.Conflict(ErrorCodes.SubjectCodeTaken, "A subject with this code already exists."); }
        return Map(entity);
    }

    public async Task<Result<SubjectDeleteOutcome>> DeleteAsync(int id, CancellationToken ct)
    {
        var entity = await work.Subjects.GetByIdAsync(id, ct);
        if (entity is null) return Error.NotFound(ErrorCodes.SubjectNotFound, "The subject was not found.");
        if (await work.Subjects.HasResourcesAsync(id, ct)) { entity.IsActive = false; await work.SaveChangesAsync(ct); return new SubjectDeleteOutcome("deactivated"); }
        work.Subjects.Remove(entity); await work.SaveChangesAsync(ct); return new SubjectDeleteOutcome("deleted");
    }

    private async Task<(List<SubjectSpecialization>? Items, Error? Error)> ResolveLinks(IReadOnlyList<SubjectSpecializationRequest> requests, CancellationToken ct)
    {
        var ids = new HashSet<int>(); var links = new List<SubjectSpecialization>();
        foreach (var request in requests)
        {
            if (!ids.Add(request.SpecializationId)) return (null, Error.Validation(new Dictionary<string, string[]> { ["specializations"] = ["Specializations must not contain duplicate IDs."] }));
            var specialization = await work.Specializations.GetByIdAsync(request.SpecializationId, ct);
            if (specialization is null || !specialization.IsActive) return (null, Error.NotFound(ErrorCodes.SpecializationNotFound, "A selected specialization was not found or is inactive."));
            links.Add(new SubjectSpecialization { SpecializationId = specialization.Id, Specialization = specialization, Level = request.Level, Semester = request.Semester });
        }
        return (links, null);
    }

    private static Error? Validate(SubjectRequest r)
    {
        var d = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(r.Name) || r.Name.Trim().Length > 150) d["name"] = ["Name is required and must not exceed 150 characters."];
        if (string.IsNullOrWhiteSpace(r.Code) || r.Code.Trim().Length > 50) d["code"] = ["Code is required and must not exceed 50 characters."];
        if (r.Description?.Length > 1000) d["description"] = ["Description must not exceed 1000 characters."];
        if (r.Specializations is null || r.Specializations.Count == 0) d["specializations"] = ["At least one specialization is required."];
        else
        {
            if (r.Specializations.Any(x => x.Level is < 1 or > 4)) d["specializations.level"] = ["Level must be between 1 and 4."];
            if (r.Specializations.Any(x => x.Semester is < 1 or > 2)) d["specializations.semester"] = ["Semester must be 1 or 2."];
        }
        return d.Count == 0 ? null : Error.Validation(d);
    }

    private static SubjectDto Map(Subject x, byte? level = null, byte? semester = null, int? specId = null)
    {
        var links = x.SubjectSpecializations.AsEnumerable();
        if (level.HasValue || semester.HasValue || specId.HasValue)
            links = links.Where(s => (!level.HasValue || s.Level == level) && (!semester.HasValue || s.Semester == semester) && (!specId.HasValue || s.SpecializationId == specId));
        return new SubjectDto(x.Id, x.Code, x.Name, x.Description, x.IsActive, links.Select(s => new SubjectSpecializationDto(s.SpecializationId, s.Specialization.Name, s.Specialization.Code, s.Level, s.Semester)).ToArray());
    }
}

