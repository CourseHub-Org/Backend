using CourseHub.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CourseHub.DAL.Configurations;

public sealed class UserUploadQuotaConfiguration : IEntityTypeConfiguration<UserUploadQuota>
{
    public void Configure(EntityTypeBuilder<UserUploadQuota> b)
    {
        b.ToTable("UserUploadQuotas", table =>
            table.HasCheckConstraint("CK_UserUploadQuotas_UsedBytes_NonNegative", "[UsedBytes] >= 0"));
        b.HasKey(x => x.UserId);
        b.Property(x => x.UserId).HasMaxLength(450);
        b.HasOne(x => x.User).WithOne().HasForeignKey<UserUploadQuota>(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> b)
    {
        b.ToTable("RefreshTokens");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.UserId).HasMaxLength(450);
        b.Property(x => x.TokenHash).HasColumnType("char(64)").IsRequired();
        b.Property(x => x.PreviousTokenHash).HasColumnType("char(64)");
        b.Property(x => x.IsPersistent).HasDefaultValue(false);
        b.Property(x => x.ProtectedCurrentToken).HasMaxLength(512).IsUnicode(false);
        b.HasIndex(x => x.TokenHash).IsUnique();
        b.HasIndex(x => x.PreviousTokenHash).IsUnique().HasFilter("[PreviousTokenHash] IS NOT NULL");
        b.HasIndex(x => x.UserId);
        b.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> b)
    {
        b.ToTable("Notifications");
        b.HasKey(x => x.Id);
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(40).IsRequired();
        b.Property(x => x.Title).HasMaxLength(150).IsRequired();
        b.Property(x => x.Message).HasMaxLength(500).IsRequired();
        b.Property(x => x.Link).HasMaxLength(300);
        b.Property(x => x.CreatedAtUtc).HasColumnType("datetime2");
        b.Property(x => x.ReadAtUtc).HasColumnType("datetime2");
        b.HasIndex(x => new { x.RecipientId, x.CreatedAtUtc, x.Id }).IsDescending(false, true, true);
        b.HasIndex(x => new { x.RecipientId, x.ReadAtUtc });
        b.HasOne(x => x.Recipient).WithMany().HasForeignKey(x => x.RecipientId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Actor).WithMany().HasForeignKey(x => x.ActorId).OnDelete(DeleteBehavior.NoAction);
    }
}

public sealed class ResourceQuestionConfiguration : IEntityTypeConfiguration<ResourceQuestion>
{
    public void Configure(EntityTypeBuilder<ResourceQuestion> b)
    {
        b.ToTable("ResourceQuestions");
        b.HasKey(x => x.Id);
        b.Property(x => x.Text).HasMaxLength(2000).IsRequired();
        b.HasIndex(x => new { x.ResourceId, x.CreatedAt, x.Id });
        b.HasOne(x => x.Resource).WithMany().HasForeignKey(x => x.ResourceId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Author).WithMany().HasForeignKey(x => x.AuthorId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class ResourceAnswerConfiguration : IEntityTypeConfiguration<ResourceAnswer>
{
    public void Configure(EntityTypeBuilder<ResourceAnswer> b)
    {
        b.ToTable("ResourceAnswers");
        b.HasKey(x => x.Id);
        b.Property(x => x.Text).HasMaxLength(2000).IsRequired();
        b.HasIndex(x => new { x.QuestionId, x.CreatedAt, x.Id });
        b.HasOne(x => x.Question).WithMany(x => x.Answers).HasForeignKey(x => x.QuestionId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Author).WithMany().HasForeignKey(x => x.AuthorId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class ResourceChangeRequestConfiguration : IEntityTypeConfiguration<ResourceChangeRequest>
{
    public void Configure(EntityTypeBuilder<ResourceChangeRequest> b)
    {
        b.ToTable("ResourceChangeRequests");
        b.HasKey(x => x.Id);
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Category).HasMaxLength(30).IsRequired();
        b.Property(x => x.Title).HasMaxLength(200).IsRequired();
        b.Property(x => x.Description).HasMaxLength(1000);
        b.Property(x => x.FileName).HasMaxLength(255);
        b.Property(x => x.ContentType).HasMaxLength(100);
        b.Property(x => x.StoredPath).HasMaxLength(255);
        b.Property(x => x.ExternalUrl).HasMaxLength(2048);
        b.Property(x => x.RejectionReason).HasMaxLength(1000);
        b.Property(x => x.Version).IsRowVersion();
        b.HasIndex(x => new { x.Status, x.CreatedAt });
        b.HasIndex(x => new { x.RequesterId, x.CreatedAt });
        b.HasOne(x => x.Requester).WithMany().HasForeignKey(x => x.RequesterId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Subject).WithMany().HasForeignKey(x => x.SubjectId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class ProfileChangeRequestConfiguration : IEntityTypeConfiguration<ProfileChangeRequest>
{
    public void Configure(EntityTypeBuilder<ProfileChangeRequest> b)
    {
        b.ToTable("ProfileChangeRequests");
        b.HasKey(x => x.Id);
        b.Property(x => x.UserId).HasMaxLength(450).IsRequired();
        b.Property(x => x.PreviousFullName).HasMaxLength(150).IsRequired();
        b.Property(x => x.PreviousStudentCode).HasMaxLength(50);
        b.Property(x => x.RequestedFullName).HasMaxLength(150);
        b.Property(x => x.RequestedStudentCode).HasMaxLength(50);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(x => x.ReviewedById).HasMaxLength(450);
        b.Property(x => x.RejectionReason).HasMaxLength(1000);
        b.Property(x => x.CreatedAtUtc).HasColumnType("datetime2");
        b.Property(x => x.ReviewedAtUtc).HasColumnType("datetime2");
        b.HasIndex(x => new { x.Status, x.CreatedAtUtc });
        b.HasIndex(x => new { x.UserId, x.CreatedAtUtc });
        b.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.ReviewedBy).WithMany().HasForeignKey(x => x.ReviewedById).OnDelete(DeleteBehavior.NoAction);
        b.HasOne(x => x.PreviousSpecialization).WithMany().HasForeignKey(x => x.PreviousSpecializationId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne(x => x.RequestedSpecialization).WithMany().HasForeignKey(x => x.RequestedSpecializationId).OnDelete(DeleteBehavior.NoAction);
    }
}

public sealed class ResourceReportConfiguration : IEntityTypeConfiguration<ResourceReport>
{
    public void Configure(EntityTypeBuilder<ResourceReport> b)
    {
        b.ToTable("ResourceReports");
        b.HasKey(x => x.Id);
        b.Property(x => x.Reason).HasConversion<string>().HasMaxLength(30);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Details).HasMaxLength(1000).IsRequired();
        b.HasIndex(x => new { x.ResourceId, x.ReporterId }).IsUnique();
        b.HasIndex(x => new { x.CreatedAt, x.Id }).IsDescending();
        b.HasOne(x => x.Resource).WithMany().HasForeignKey(x => x.ResourceId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Reporter).WithMany().HasForeignKey(x => x.ReporterId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class ResourceFeedbackConfiguration : IEntityTypeConfiguration<ResourceFeedback>
{
    public void Configure(EntityTypeBuilder<ResourceFeedback> b)
    {
        b.ToTable("ResourceFeedback", t =>
        {
            t.HasCheckConstraint("CK_ResourceFeedback_Stars", "[Stars] IS NULL OR [Stars] BETWEEN 1 AND 5");
        });
        b.HasKey(x => new { x.ResourceId, x.UserId });
        b.Property(x => x.Review).HasMaxLength(1000);
        b.HasOne(x => x.Resource).WithMany().HasForeignKey(x => x.ResourceId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class BlacklistedEmailConfiguration : IEntityTypeConfiguration<BlacklistedEmail>
{
    public void Configure(EntityTypeBuilder<BlacklistedEmail> b)
    {
        b.ToTable("BlacklistedEmails");
        b.HasKey(x => x.NormalizedEmail);
        b.Property(x => x.NormalizedEmail).HasMaxLength(256).IsRequired();
        b.Property(x => x.BlacklistedAtUtc).HasColumnType("datetime2");
    }
}

public sealed class AuditLogConfiguration : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> b)
    {
        b.ToTable("AuditLogs");
        b.HasKey(x => x.Id);
        b.Property(x => x.ActorId).HasMaxLength(450).IsRequired();
        b.Property(x => x.ActorName).HasMaxLength(150).IsRequired();
        b.Property(x => x.ActorRole).HasMaxLength(50).IsRequired();
        b.Property(x => x.HttpMethod).HasMaxLength(10).IsRequired();
        b.Property(x => x.Path).HasMaxLength(500).IsRequired();
        b.Property(x => x.OccurredAtUtc).HasColumnType("datetime2");
        b.HasIndex(x => new { x.OccurredAtUtc, x.Id }).IsDescending(true, true);
        b.HasIndex(x => x.ActorId);
    }
}

public sealed class SiteVisitorConfiguration : IEntityTypeConfiguration<SiteVisitor>
{
    public void Configure(EntityTypeBuilder<SiteVisitor> b)
    {
        b.ToTable("SiteVisitors");
        b.HasKey(x => x.Id);
        b.Property(x => x.FirstSeenAtUtc).HasColumnType("datetime2");
        b.Property(x => x.LastSeenAtUtc).HasColumnType("datetime2");
        b.HasIndex(x => x.LastSeenAtUtc);
        b.HasIndex(x => x.FirstSeenAtUtc);
    }
}

public sealed class SiteVisitorDayConfiguration : IEntityTypeConfiguration<SiteVisitorDay>
{
    public void Configure(EntityTypeBuilder<SiteVisitorDay> b)
    {
        b.ToTable("SiteVisitorDays");
        b.HasKey(x => x.Id);
        b.Property(x => x.DayStartUtc).HasColumnType("datetime2");
        b.HasIndex(x => new { x.VisitorId, x.DayStartUtc }).IsUnique();
        b.HasIndex(x => x.DayStartUtc);
    }
}

public sealed class ApplicationUserConfiguration : IEntityTypeConfiguration<ApplicationUser>
{
    public void Configure(EntityTypeBuilder<ApplicationUser> b)
    {
        b.ToTable("Users", t =>
            // Users has an AFTER INSERT trigger (TR_Users_CreateUploadQuota). SQL Server
            // rejects OUTPUT without INTO on tables with enabled triggers (error 334).
            t.UseSqlOutputClause(false));
        b.Property(x => x.FullName).HasMaxLength(150).IsRequired();
        b.Property(x => x.StudentCode).HasMaxLength(50);
        b.Property(x => x.CreatedAt).HasColumnType("datetime2");
        b.Property(x => x.IsActive).HasDefaultValue(true);
        b.Property(x => x.IsBanned).HasDefaultValue(false);
        b.Property(x => x.IsIpBanned).HasDefaultValue(false);
        b.Property(x => x.LastKnownIpAddress).HasMaxLength(45);
        b.HasIndex(x => x.StudentCode).IsUnique().HasFilter("[StudentCode] IS NOT NULL");
        b.HasOne(x => x.Specialization).WithMany(x => x.Users).HasForeignKey(x => x.SpecializationId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class PendingRegistrationConfiguration : IEntityTypeConfiguration<PendingRegistration>
{
    public void Configure(EntityTypeBuilder<PendingRegistration> b)
    {
        b.ToTable("PendingRegistrations");
        b.HasKey(x => x.Email);
        b.Property(x => x.Email).HasMaxLength(256).IsRequired();
        b.Property(x => x.FullName).HasMaxLength(150).IsRequired();
        b.Property(x => x.StudentCode).HasMaxLength(8).IsRequired();
        b.Property(x => x.VerificationCodeHash).HasColumnType("char(64)").IsRequired();
        b.Property(x => x.VerificationCodeExpiresAtUtc).HasColumnType("datetime2");
        b.Property(x => x.CreatedAtUtc).HasColumnType("datetime2");
        b.Property(x => x.LastKnownIpAddress).HasMaxLength(45);
        b.HasIndex(x => x.StudentCode).IsUnique();
        b.HasIndex(x => x.VerificationCodeExpiresAtUtc);
    }
}

public sealed class SpecializationConfiguration : IEntityTypeConfiguration<Specialization>
{
    public void Configure(EntityTypeBuilder<Specialization> b)
    {
        b.ToTable("Specializations");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(150).IsRequired();
        b.Property(x => x.Code).HasMaxLength(20).IsRequired();
        b.Property(x => x.Description).HasMaxLength(1000);
        b.Property(x => x.IsActive).HasDefaultValue(true);
        b.HasIndex(x => x.Code).IsUnique();
    }
}

public sealed class SubjectConfiguration : IEntityTypeConfiguration<Subject>
{
    public void Configure(EntityTypeBuilder<Subject> b)
    {
        b.ToTable("Subjects");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(150).IsRequired();
        b.Property(x => x.Code).HasMaxLength(50).IsRequired();
        b.Property(x => x.Description).HasMaxLength(1000);
        b.Property(x => x.IsActive).HasDefaultValue(true);
        b.HasIndex(x => x.Code).IsUnique();
    }
}

public sealed class SubjectSpecializationConfiguration : IEntityTypeConfiguration<SubjectSpecialization>
{
    public void Configure(EntityTypeBuilder<SubjectSpecialization> b)
    {
        b.ToTable("SubjectSpecializations", t =>
        {
            t.HasCheckConstraint("CK_SubjectSpecializations_Level", "[AcademicYear] BETWEEN 1 AND 4");
            t.HasCheckConstraint("CK_SubjectSpecializations_Semester", "[Semester] BETWEEN 1 AND 2");
        });
        b.HasKey(x => new { x.SubjectId, x.SpecializationId });
        b.Property(x => x.Level).HasColumnName("AcademicYear").HasColumnType("tinyint");
        b.Property(x => x.Semester).HasColumnType("tinyint");
        b.HasIndex(x => new { x.SpecializationId, x.Level, x.Semester });
        b.HasOne(x => x.Subject).WithMany(x => x.SubjectSpecializations).HasForeignKey(x => x.SubjectId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Specialization).WithMany(x => x.SubjectSpecializations).HasForeignKey(x => x.SpecializationId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class ResourceConfiguration : IEntityTypeConfiguration<Resource>
{
    public void Configure(EntityTypeBuilder<Resource> b)
    {
        b.ToTable("Resources", t =>
        {
            // Allowed categories are the FileTypes catalog, managed by the super admin.
            // Resources has a database trigger enforcing upload quotas. SQL Server
            // rejects OUTPUT without INTO on tables with enabled triggers (error 334).
            t.UseSqlOutputClause(false);
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.Title).HasMaxLength(200).IsRequired();
        b.Property<string>("NormalizedTitle").HasMaxLength(200).HasComputedColumnSql("UPPER(LTRIM(RTRIM([Title])))", stored: true);
        b.Property(x => x.Description).HasMaxLength(1000);
        b.Property(x => x.Category).HasMaxLength(30).IsRequired();
        b.Property(x => x.OriginalFileName).HasMaxLength(255).IsRequired();
        b.Property(x => x.StoredFileName).HasMaxLength(255).IsRequired();
        b.Property(x => x.ContentType).HasMaxLength(100).IsRequired();
        b.Property(x => x.ExternalUrl).HasMaxLength(2048);
        b.Property(x => x.IsWebOnly).HasDefaultValue(false);
        b.Property(x => x.ContentHash).HasColumnType("char(64)").IsRequired();
        b.Property(x => x.UploadedAt).HasColumnType("datetime2");
        b.HasIndex(x => x.StoredFileName).IsUnique();
        b.HasIndex(x => new { x.SubjectId, x.ContentHash }).IsUnique();
        b.HasIndex("SubjectId", "NormalizedTitle").IsUnique().HasFilter(null);
        b.HasIndex(x => new { x.SubjectId, x.UploadedAt, x.Id }).IsDescending(false, true, true);
        b.HasIndex(x => new { x.UploadedAt, x.Id }).IsDescending(true, true);
        b.HasIndex(x => x.UploadedById);
        b.HasIndex(x => x.ApprovedById);
        b.HasOne(x => x.ParentResource).WithMany(x => x.RelatedFiles).HasForeignKey(x => x.ParentResourceId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne(x => x.Subject).WithMany(x => x.Resources).HasForeignKey(x => x.SubjectId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.UploadedBy).WithMany(x => x.UploadedResources).HasForeignKey(x => x.UploadedById).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.ApprovedBy).WithMany().HasForeignKey(x => x.ApprovedById).OnDelete(DeleteBehavior.NoAction);
    }
}

public sealed class FileTypeConfiguration : IEntityTypeConfiguration<FileType>
{
    public void Configure(EntityTypeBuilder<FileType> b)
    {
        b.ToTable("FileTypes");
        b.HasKey(x => x.Id);
        b.Property(x => x.Code).HasMaxLength(30).IsRequired();
        b.Property(x => x.Label).HasMaxLength(80).IsRequired();
        b.HasIndex(x => x.Code).IsUnique();
    }
}


