using CourseHub.Domain.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace CourseHub.DAL;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<ApplicationUser, IdentityRole, string>(options)
{
    public DbSet<Specialization> Specializations => Set<Specialization>();
    public DbSet<Subject> Subjects => Set<Subject>();
    public DbSet<SubjectSpecialization> SubjectSpecializations => Set<SubjectSpecialization>();
    public DbSet<Resource> Resources => Set<Resource>();
    public DbSet<ResourceFeedback> ResourceFeedback => Set<ResourceFeedback>();
    public DbSet<ResourceReport> ResourceReports => Set<ResourceReport>();
    public DbSet<ResourceQuestion> ResourceQuestions => Set<ResourceQuestion>();
    public DbSet<ResourceAnswer> ResourceAnswers => Set<ResourceAnswer>();
    public DbSet<ResourceChangeRequest> ResourceChangeRequests => Set<ResourceChangeRequest>();
    public DbSet<ProfileChangeRequest> ProfileChangeRequests => Set<ProfileChangeRequest>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<BlacklistedEmail> BlacklistedEmails => Set<BlacklistedEmail>();
    public DbSet<PendingRegistration> PendingRegistrations => Set<PendingRegistration>();
    public DbSet<SiteVisitor> SiteVisitors => Set<SiteVisitor>();
    public DbSet<SiteVisitorDay> SiteVisitorDays => Set<SiteVisitorDay>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<UserUploadQuota> UserUploadQuotas => Set<UserUploadQuota>();
    public DbSet<FileType> FileTypes => Set<FileType>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.Entity<ApplicationUser>().ToTable("Users");
        builder.Entity<IdentityRole>().ToTable("Roles");
        builder.Entity<IdentityUserRole<string>>().ToTable("UserRoles");
        builder.Entity<IdentityUserClaim<string>>().ToTable("UserClaims");
        builder.Entity<IdentityUserLogin<string>>().ToTable("UserLogins");
        builder.Entity<IdentityUserToken<string>>().ToTable("UserTokens");
        builder.Entity<IdentityRoleClaim<string>>().ToTable("RoleClaims");
        builder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }
}


