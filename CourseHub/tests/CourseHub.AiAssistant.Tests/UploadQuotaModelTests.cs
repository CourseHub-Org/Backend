using CourseHub.DAL;
using CourseHub.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Xunit;

namespace CourseHub.AiAssistant.Tests;

public sealed class UploadQuotaModelTests
{
    [Fact]
    public void UploadQuota_IsOneNonNegativeCounterPerUser()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer("Server=(localdb)\\mssqllocaldb;Database=CourseHubModelOnly;Trusted_Connection=True")
            .Options;
        using var db = new AppDbContext(options);

        var entity = db.GetService<IDesignTimeModel>().Model.FindEntityType(typeof(UserUploadQuota));
        Assert.NotNull(entity);
        Assert.Equal("UserUploadQuotas", entity.GetTableName());
        Assert.Equal(nameof(UserUploadQuota.UserId), Assert.Single(entity.FindPrimaryKey()!.Properties).Name);
        Assert.Contains(entity.GetCheckConstraints(), constraint => constraint.Name == "CK_UserUploadQuotas_UsedBytes_NonNegative");
    }
}
