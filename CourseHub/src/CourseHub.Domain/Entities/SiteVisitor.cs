namespace CourseHub.Domain.Entities;

/// <summary>A pseudonymous browser identifier used for aggregate, first-party visit analytics.</summary>
public sealed class SiteVisitor
{
    public Guid Id { get; set; }
    public DateTime FirstSeenAtUtc { get; set; }
    public DateTime LastSeenAtUtc { get; set; }
    public int VisitCount { get; set; }
}
