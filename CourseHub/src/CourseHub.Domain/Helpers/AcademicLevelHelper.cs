namespace CourseHub.Domain.Helpers;

public readonly record struct AcademicStanding(int Level, bool IsGraduated, short GraduationYear);

public static class AcademicLevelHelper
{
    public const int MaxLevel = 4;

    /// <summary>
    /// Computes a student's academic standing from enrollment year.
    /// The academic year advances annually after June (starting July 1, month &gt; 6).
    /// Level is capped at 4; beyond level 4 the student is considered graduated
    /// with GraduationYear = enrollmentYear + 4.
    /// </summary>
    public static AcademicStanding Calculate(short enrollmentYear, DateTimeOffset now)
    {
        var academicYear = now.Month > 6 ? now.Year : now.Year - 1;
        var rawLevel = academicYear - enrollmentYear + 1;
        var level = Math.Clamp(rawLevel, 1, MaxLevel);
        var isGraduated = rawLevel > MaxLevel;
        var graduationYear = (short)(enrollmentYear + MaxLevel);
        return new AcademicStanding(level, isGraduated, graduationYear);
    }

    public static AcademicStanding Calculate(short enrollmentYear, DateTime utcNow) =>
        Calculate(enrollmentYear, new DateTimeOffset(DateTime.SpecifyKind(utcNow, DateTimeKind.Utc)));

    public static int GetLevel(short enrollmentYear, DateTimeOffset now) =>
        Calculate(enrollmentYear, now).Level;

    public static int GetLevel(short enrollmentYear, DateTime utcNow) =>
        Calculate(enrollmentYear, utcNow).Level;
}
