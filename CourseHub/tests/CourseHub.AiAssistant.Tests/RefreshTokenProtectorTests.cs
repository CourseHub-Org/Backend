using CourseHub.BLL.Options;
using CourseHub.BLL.Services;
using Microsoft.Extensions.Options;
using Xunit;

namespace CourseHub.AiAssistant.Tests;

public sealed class RefreshTokenProtectorTests
{
    [Fact]
    public void ProtectedRefreshToken_CanBeRecoveredAcrossServiceInstances()
    {
        var options = Options.Create(new JwtOptions { Key = "stable-test-signing-key-with-enough-entropy" });
        var firstInstance = new RefreshTokenProtector(options);
        var secondInstance = new RefreshTokenProtector(options);
        const string rawToken = "opaque-refresh-token-value";

        var protectedToken = firstInstance.Protect(rawToken);

        Assert.True(secondInstance.TryUnprotect(protectedToken, out var recovered));
        Assert.Equal(rawToken, recovered);
    }

    [Fact]
    public void ProtectedRefreshToken_CannotBeOpenedWithAnotherSigningKey()
    {
        var protectedToken = new RefreshTokenProtector(Options.Create(new JwtOptions { Key = "first-test-key" }))
            .Protect("opaque-refresh-token-value");
        var otherInstance = new RefreshTokenProtector(Options.Create(new JwtOptions { Key = "second-test-key" }));

        Assert.False(otherInstance.TryUnprotect(protectedToken, out _));
    }
}
