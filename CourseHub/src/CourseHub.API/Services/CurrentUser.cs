using System.Security.Claims;
using CourseHub.BLL.Abstractions;

namespace CourseHub.Services;

public sealed class CurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    private ClaimsPrincipal? User => accessor.HttpContext?.User;
    public string? UserId => User?.FindFirstValue(ClaimTypes.NameIdentifier) ?? User?.FindFirstValue("sub");
    public string? Role => User?.FindFirstValue("role") ?? User?.FindFirstValue(ClaimTypes.Role);
    public bool IsAuthenticated => User?.Identity?.IsAuthenticated == true;
    public bool IsAdmin => string.Equals(Role, Domain.Constants.Roles.Admin, StringComparison.Ordinal);
    public bool IsCohortAdmin => string.Equals(Role, Domain.Constants.Roles.CohortAdmin, StringComparison.Ordinal);
    public short? EnrollmentYear => short.TryParse(User?.FindFirstValue("enrollment_year"), out var year) ? year : null;
    public byte? SuggestedLevel => byte.TryParse(User?.FindFirstValue("suggested_level"), out var level) ? level : null;
}
