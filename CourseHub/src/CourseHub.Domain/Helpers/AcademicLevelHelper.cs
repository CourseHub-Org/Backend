namespace CourseHub.Domain.Helpers;

public readonly record struct AcademicStanding(int Level, bool IsGraduated, short GraduationYear);

public static class AcademicLevelHelper
{
    public const int MaxLevel = 4;

    /// <summary>
    /// Computes a student's academic standing from enrollment year.
    /// The academic year advances annually after June, using Africa/Cairo time.
    /// Level is capped at 4; beyond level 4 the student is graduated
    /// and GraduationYear is enrollmentYear + 4 (the graduation batch).
    /// </summary>
    public static AcademicStanding Calculate(short enrollmentYear, DateTimeOffset now)
    {
        var local = TimeZoneInfo.ConvertTime(now, CairoTimeZone());
        var academicYear = local.Month > 6 ? local.Year : local.Year - 1;
        var rawLevel = academicYear - enrollmentYear + 1;
        var level = Math.Clamp(rawLevel, 1, MaxLevel);
        var isGraduated = rawLevel > MaxLevel;
        var graduationYear = (short)(enrollmentYear + MaxLevel);
        return new AcademicStanding(level, isGraduated, graduationYear);
    }

    public static (int? Level, bool IsGraduated, short? GraduationYear) Describe(short? enrollmentYear, DateTimeOffset now)
    {
        if (enrollmentYear is null) return (null, false, null);
        var standing = Calculate(enrollmentYear.Value, now);
        return (standing.Level, standing.IsGraduated, standing.IsGraduated ? standing.GraduationYear : null);
    }

    private static TimeZoneInfo CairoTimeZone() =>
        TimeZoneInfo.TryFindSystemTimeZoneById("Africa/Cairo", out var cairo)
            ? cairo
            : TimeZoneInfo.FindSystemTimeZoneById("Egypt Standard Time");

    public static AcademicStanding Calculate(short enrollmentYear, DateTime utcNow) =>
        Calculate(enrollmentYear, new DateTimeOffset(DateTime.SpecifyKind(utcNow, DateTimeKind.Utc)));

    public static int GetLevel(short enrollmentYear, DateTimeOffset now) =>
        Calculate(enrollmentYear, now).Level;

    public static int GetLevel(short enrollmentYear, DateTime utcNow) =>
        Calculate(enrollmentYear, utcNow).Level;
}
