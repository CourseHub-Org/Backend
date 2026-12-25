using System.Reflection;
using System.Text.Json;
using CourseHub.BLL.Abstractions;
using CourseHub.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CourseHub.DAL.Seeding;

public sealed class CurriculumSeeder(AppDbContext db, IFileStorage storage, ILogger<CurriculumSeeder> logger)
{
    private const string ResourceName = "CourseHub.DAL.Seeding.curriculum.json";

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        await using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"Embedded curriculum data '{ResourceName}' was not found.");
        var curriculum = await JsonSerializer.DeserializeAsync<CurriculumSeed>(stream,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true }, cancellationToken)
            ?? throw new InvalidOperationException("The embedded curriculum data is empty.");

        var addedSpecializations = 0;
        var specializations = await db.Specializations.ToDictionaryAsync(x => x.Code, cancellationToken);
        foreach (var item in curriculum.Specializations)
        {
            var code = Normalize(item.Code);
            if (specializations.TryGetValue(code, out var existing))
            {
                existing.Name = item.Name.Trim();
                existing.IsActive = true;
                continue;
            }

            var specialization = new Specialization { Code = code, Name = item.Name.Trim(), IsActive = true };
            db.Specializations.Add(specialization);
            specializations.Add(code, specialization);
            addedSpecializations++;
        }
        await db.SaveChangesAsync(cancellationToken);

        var subjects = await db.Subjects
            .Include(x => x.SubjectSpecializations)
                .ThenInclude(x => x.Specialization)
            .Include(x => x.Resources)
            .ToDictionaryAsync(x => Normalize(x.Code), cancellationToken);

        var addedSubjects = 0;
        var addedLinks = 0;
        var updatedLinks = 0;
        var removedLinks = 0;
        foreach (var item in curriculum.Subjects)
        {
            var code = Normalize(item.Code);
            if (!subjects.TryGetValue(code, out var subject))
            {
                subject = new Subject { Code = code, Name = item.Name.Trim(), IsActive = true };
                db.Subjects.Add(subject);
                subjects.Add(code, subject);
                addedSubjects++;
            }
            else
            {
                subject.Name = item.Name.Trim();
                subject.IsActive = true;
            }

            var expectedCodes = item.Specializations.Select(x => Normalize(x.Code)).ToHashSet(StringComparer.Ordinal);
            var staleLinks = subject.SubjectSpecializations
                .Where(x => !expectedCodes.Contains(x.Specialization.Code))
                .ToList();
            db.Set<SubjectSpecialization>().RemoveRange(staleLinks);
            removedLinks += staleLinks.Count;

            foreach (var link in item.Specializations)
            {
                var specializationCode = Normalize(link.Code);
                if (!specializations.TryGetValue(specializationCode, out var specialization))
                    throw new InvalidOperationException($"Curriculum references unknown specialization '{specializationCode}'.");

                var existingLink = subject.SubjectSpecializations
                    .FirstOrDefault(x => x.SpecializationId == specialization.Id);
                if (existingLink is null)
                {
                    subject.SubjectSpecializations.Add(new SubjectSpecialization
                    {
                        Subject = subject,
                        Specialization = specialization,
                        SpecializationId = specialization.Id,
                        Level = link.Level,
                        Semester = link.Semester
                    });
                    addedLinks++;
                }
                else if (existingLink.Level != link.Level || existingLink.Semester != link.Semester)
                {
                    existingLink.Level = link.Level;
                    existingLink.Semester = link.Semester;
                    updatedLinks++;
                }
            }
        }

        var excludedCodes = curriculum.ExcludedSubjectCodes.Select(Normalize).ToHashSet(StringComparer.Ordinal);
        var excludedSubjects = subjects.Values.Where(x => excludedCodes.Contains(Normalize(x.Code))).ToList();
        var removedResources = excludedSubjects.Sum(x => x.Resources.Count);
        var filesToDelete = excludedSubjects.SelectMany(x => x.Resources)
            .Where(x => x.ExternalUrl is null)
            .Select(x => x.StoredFileName)
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        var excludedResourceIds = excludedSubjects.SelectMany(x => x.Resources).Select(x => x.Id).ToArray();
        var children = await db.Resources.Where(x => x.ParentResourceId.HasValue && excludedResourceIds.Contains(x.ParentResourceId.Value)).ToListAsync(cancellationToken);
        foreach (var child in children) child.ParentResourceId = null;
        await db.SaveChangesAsync(cancellationToken);
        db.Resources.RemoveRange(excludedSubjects.SelectMany(x => x.Resources));
        db.Subjects.RemoveRange(excludedSubjects);
        removedLinks += excludedSubjects.Sum(x => x.SubjectSpecializations.Count);

        await db.SaveChangesAsync(cancellationToken);

        var deletedFiles = 0;
        foreach (var file in filesToDelete)
        {
            try
            {
                await storage.DeleteAsync(file, cancellationToken);
                deletedFiles++;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                logger.LogError(exception, "Could not delete stored file {StoredFileName} for an excluded course.", file);
            }
        }

        logger.LogInformation(
            "Curriculum sync complete: {AddedSpecializations} specializations, {AddedSubjects} subjects added, " +
            "{AddedLinks} links added, {UpdatedLinks} links updated, {RemovedLinks} links removed, " +
            "{RemovedSubjects} excluded subjects and {RemovedResources} resources removed, {DeletedFiles} files deleted.",
            addedSpecializations, addedSubjects, addedLinks, updatedLinks, removedLinks,
            excludedSubjects.Count, removedResources, deletedFiles);
    }

    private static string Normalize(string code) => code.Trim().ToUpperInvariant();

    private sealed record CurriculumSeed(
        string Source,
        List<SpecializationSeed> Specializations,
        List<string> ExcludedSubjectCodes,
        List<SubjectSeed> Subjects);
    private sealed record SpecializationSeed(string Code, string Name);
    private sealed record SubjectSeed(string Code, string Name, int CreditHours, List<SubjectLinkSeed> Specializations);
    private sealed record SubjectLinkSeed(string Code, byte Level, byte Semester);
}
