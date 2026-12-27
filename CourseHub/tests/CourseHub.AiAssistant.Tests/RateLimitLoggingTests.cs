using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Xunit;

namespace CourseHub.AiAssistant.Tests;

public sealed class RateLimitLoggingTests
{
    [Fact]
    public void NamedEndpointPolicy_IsReportedForNonAiRoutes()
    {
        var context = MakeContext("/api/resources", "upload");

        Assert.Equal("upload", CourseHub.Program.GetRateLimitPolicyName(context));
    }

    [Fact]
    public void AiRoute_ReportsGlobalAndEndpointPolicies()
    {
        var context = MakeContext("/api/ai-assistant/analyze", "ai-assistant");

        Assert.Equal("global:ai-daily; endpoint:ai-assistant", CourseHub.Program.GetRateLimitPolicyName(context));
    }

    [Fact]
    public void AiRouteWithoutEndpointPolicy_ReportsGlobalPolicy()
    {
        var context = MakeContext("/api/ai-assistant/analyze");

        Assert.Equal("global:ai-daily", CourseHub.Program.GetRateLimitPolicyName(context));
    }

    private static HttpContext MakeContext(string path, string? policy = null)
    {
        var context = new DefaultHttpContext();
        context.Request.Path = path;
        var metadata = policy is null
            ? new EndpointMetadataCollection()
            : new EndpointMetadataCollection(new EnableRateLimitingAttribute(policy));
        context.SetEndpoint(new Endpoint(_ => Task.CompletedTask, metadata, "test"));
        return context;
    }
}
