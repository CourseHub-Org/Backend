namespace CourseHub.BLL.Results;

public sealed class UniqueConstraintViolationException(string indexName) : Exception("A unique value already exists.")
{
    public string IndexName { get; } = indexName;
}
