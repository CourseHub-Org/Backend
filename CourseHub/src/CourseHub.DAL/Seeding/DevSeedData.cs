using System.Reflection;
using System.Text.Json;
using CourseHub.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CourseHub.DAL.Seeding;

public sealed class DevSeedData(AppDbContext db, ILogger<DevSeedData> logger)
{
    private const string ResourceName = "CourseHub.DAL.Seeding.curriculum.json";

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        await using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"Embedded curriculum data '{ResourceName}' was not found.");
        var curriculum = await JsonSerializer.DeserializeAsync<CurriculumSeed>(stream, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }, cancellationToken)
            ?? throw new InvalidOperationException("The embedded curriculum data is empty.");

        var insertedSpecializations = 0;
        foreach (var item in curriculum.Specializations)
        {
            var code = item.Code.Trim().ToUpperInvariant();
            if (await db.Specializations.AnyAsync(x => x.Code == code, cancellationToken)) continue;
            db.Specializations.Add(new Specialization { Code = code, Name = item.Name.Trim(), IsActive = true });
            insertedSpecializations++;
        }
        await db.SaveChangesAsync(cancellationToken);

        var specializations = await db.Specializations
            .Where(x => curriculum.Specializations.Select(s => s.Code).Contains(x.Code))
            .ToDictionaryAsync(x => x.Code, cancellationToken);
        var subjects = await db.Subjects
            .Include(x => x.SubjectSpecializations)
            .ToDictionaryAsync(x => x.Code, cancellationToken);
        var insertedSubjects = 0;
        var insertedLinks = 0;

        foreach (var item in curriculum.Subjects)
        {
            if (!subjects.TryGetValue(item.Code, out var subject))
            {
                subject = new Subject { Code = item.Code.Trim().ToUpperInvariant(), Name = item.Name.Trim(), IsActive = true };
                db.Subjects.Add(subject);
                subjects.Add(subject.Code, subject);
                insertedSubjects++;
            }

            foreach (var link in item.Specializations)
            {
                var specializationCode = link.Code.Trim().ToUpperInvariant();
                if (!specializations.TryGetValue(specializationCode, out var specialization))
                    throw new InvalidOperationException($"Curriculum references unknown specialization '{specializationCode}'.");
                if (subject.SubjectSpecializations.Any(x => x.SpecializationId == specialization.Id)) continue;
                subject.SubjectSpecializations.Add(new SubjectSpecialization
                {
                    SpecializationId = specialization.Id,
                    Specialization = specialization,
                    Level = link.Level,
                    Semester = link.Semester
                });
                insertedLinks++;
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation(
            "Development curriculum seed complete: added {Specializations} specializations, {Subjects} subjects, and {Links} links.",
            insertedSpecializations, insertedSubjects, insertedLinks);
    }

    private sealed record CurriculumSeed(string Source, List<SpecializationSeed> Specializations, List<SubjectSeed> Subjects);
    private sealed record SpecializationSeed(string Code, string Name);
    private sealed record SubjectSeed(string Code, string Name, int CreditHours, List<SubjectLinkSeed> Specializations);
    private sealed record SubjectLinkSeed(string Code, byte Level, byte Semester);
}

