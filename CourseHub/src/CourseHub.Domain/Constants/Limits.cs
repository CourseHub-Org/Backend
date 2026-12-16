namespace CourseHub.Domain.Constants;

public static class Roles
{
    public const string Student = "Student";
    public const string Admin = "Admin";
    public const string CohortAdmin = "CohortAdmin";
}

public static class Limits
{
    public const int StudentCodeLength = 8;
    public const long MaxFileSizeBytes = 50 * 1024 * 1024;
    public const long MaxUploadRequestSizeBytes = 51 * 1024 * 1024;
    public const long MaxUserUploadBytes = 50 * 1024 * 1024;
    public const int MaxPageSize = 50;
}
