using CourseHub.DAL;
using CourseHub.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CourseHub.AiAssistant.Tests;

public sealed class RefreshTokenModelTests
{
    [Fact]
    public void RefreshTokens_HaveIndexedCurrentAndReplayHashes()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer("Server=(localdb)\\mssqllocaldb;Database=CourseHubModelOnly;Trusted_Connection=True")
            .Options;
        using var db = new AppDbContext(options);

        var entity = db.Model.FindEntityType(typeof(RefreshToken));
        Assert.NotNull(entity);
        Assert.Equal("RefreshTokens", entity.GetTableName());
        Assert.Equal(nameof(RefreshToken.Id), Assert.Single(entity.FindPrimaryKey()!.Properties).Name);

        var currentHashIndex = Assert.Single(entity.GetIndexes(), index => index.Properties.SingleOrDefault()?.Name == nameof(RefreshToken.TokenHash));
        var previousHashIndex = Assert.Single(entity.GetIndexes(), index => index.Properties.SingleOrDefault()?.Name == nameof(RefreshToken.PreviousTokenHash));
        Assert.True(currentHashIndex.IsUnique);
        Assert.True(previousHashIndex.IsUnique);
        Assert.Equal("[PreviousTokenHash] IS NOT NULL", previousHashIndex.GetFilter());

        var isPersistent = entity.FindProperty(nameof(RefreshToken.IsPersistent));
        Assert.NotNull(isPersistent);
        Assert.Equal(false, isPersistent.GetDefaultValue());
    }
}
