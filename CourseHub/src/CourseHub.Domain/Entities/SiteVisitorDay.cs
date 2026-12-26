namespace CourseHub.Domain.Entities;

public sealed class SiteVisitorDay
{
    public long Id { get; set; }
    public Guid VisitorId { get; set; }
    public DateTime DayStartUtc { get; set; }
    public int PageViews { get; set; }
}
