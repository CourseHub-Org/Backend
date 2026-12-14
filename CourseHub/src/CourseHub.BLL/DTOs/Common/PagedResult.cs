namespace CourseHub.BLL.DTOs.Common;

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount, int TotalPages, string? Message = null);
