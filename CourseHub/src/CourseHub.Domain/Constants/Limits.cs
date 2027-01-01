namespace CourseHub.Domain.Constants;

public static class Roles
{
    public const string Student = "Student";
    public const string Graduated = "Graduated";
    public const string Admin = "Admin";
    public const string CohortAdmin = "CohortAdmin";
    public const string UploaderRoles = Student + "," + Graduated + "," + Admin + "," + CohortAdmin;

    public static bool IsStudentAccount(string? role) =>
        string.Equals(role, Student, StringComparison.Ordinal) || string.Equals(role, Graduated, StringComparison.Ordinal);
}

public static class Limits
{
    public const int StudentCodeLength = 8;
    public const long MaxFileSizeBytes = 3 * 1024 * 1024;
    public const long MaxUploadRequestSizeBytes = 4 * 1024 * 1024;
    public const long MaxUserUploadBytes = 50 * 1024 * 1024;
    public const int MaxPageSize = 50;
    public const int MaxResourceTitleLength = 50;
}
