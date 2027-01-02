using System.Reflection;
using CourseHub.BLL.Abstractions;
using CourseHub.Controllers;
using CourseHub.DAL;
using CourseHub.Domain.Entities;
using CourseHub.Domain.Constants;
using CourseHub.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using CourseHub.BLL.Options;
using Xunit;

namespace CourseHub.AiAssistant.Tests;

public sealed class AuthAndUploadContractTests
{
    [Theory]
    [InlineData(nameof(AuthController.Login))]
    [InlineData(nameof(AuthController.Refresh))]
    [InlineData(nameof(AuthController.Register))]
    [InlineData(nameof(AuthController.GoogleLogin))]
    public void AuthEntryPoints_RemainAnonymous(string actionName)
    {
        var action = GetAction<AuthController>(actionName);

        Assert.NotNull(action.GetCustomAttribute<AllowAnonymousAttribute>());
        Assert.Null(action.GetCustomAttribute<AuthorizeAttribute>());
    }

    [Theory]
    [InlineData(nameof(AuthController.Me))]
    [InlineData(nameof(AuthController.Logout))]
    [InlineData(nameof(AuthController.ChangePassword))]
    public void AccountActions_RequireAuthentication(string actionName)
    {
        var action = GetAction<AuthController>(actionName);

        Assert.NotNull(action.GetCustomAttribute<AuthorizeAttribute>());
        Assert.Null(action.GetCustomAttribute<AllowAnonymousAttribute>());
    }

    [Fact]
    public void LoginRequest_DefaultsRememberMeToFalse()
    {
        var request = new CourseHub.BLL.DTOs.Auth.LoginRequest("student@gmail.com", "Pass1234");
        Assert.False(request.RememberMe);
        var remembered = new CourseHub.BLL.DTOs.Auth.LoginRequest("student@gmail.com", "Pass1234", RememberMe: true);
        Assert.True(remembered.RememberMe);
    }

    [Fact]
    public void RememberedAccessToken_UsesTheRequestedThirtyDayLifetime()
    {
        var tokenService = new JwtTokenService(
            Options.Create(new JwtOptions { Key = new string('k', 32), AccessTokenMinutes = 120 }),
            TimeProvider.System);
        var user = new ApplicationUser { Id = "student-1", FullName = "Student" };
        var before = DateTime.UtcNow;

        tokenService.CreateAccessToken(user, Roles.Student, out var expiresAtUtc, TimeSpan.FromDays(30));

        Assert.InRange((expiresAtUtc - before).TotalDays, 29.99, 30.01);
    }

    [Fact]
    public void ResourceUpload_RequiresStudentOrAdminRoleAndMultipartBodyLimit()
    {
        var action = GetAction<ResourcesController>(nameof(ResourcesController.Upload));
        var authorization = Assert.IsType<AuthorizeAttribute>(action.GetCustomAttribute<AuthorizeAttribute>());
        var consumes = Assert.IsType<ConsumesAttribute>(action.GetCustomAttribute<ConsumesAttribute>());
        var sizeLimit = Assert.Single(action.GetCustomAttributesData(), attribute => attribute.AttributeType == typeof(RequestSizeLimitAttribute));

        Assert.Equal($"{Roles.Student},{Roles.Admin},{Roles.CohortAdmin}", authorization.Roles);
        Assert.Equal(Limits.MaxUploadRequestSizeBytes, sizeLimit.ConstructorArguments[0].Value);
        Assert.Contains("multipart/form-data", consumes.ContentTypes);
    }

    [Fact]
    public void DriveLinkUpload_RequiresTheSameUploaderRoles()
    {
        var action = GetAction<ResourcesController>(nameof(ResourcesController.AddDriveLink));
        var authorization = Assert.IsType<AuthorizeAttribute>(action.GetCustomAttribute<AuthorizeAttribute>());

        Assert.Equal($"{Roles.Student},{Roles.Admin},{Roles.CohortAdmin}", authorization.Roles);
    }

    [Fact]
    public void ResourceDownload_RemainsPublic()
    {
        var action = GetAction<ResourcesController>(nameof(ResourcesController.Download));

        Assert.NotNull(action.GetCustomAttribute<AllowAnonymousAttribute>());
        Assert.Null(action.GetCustomAttribute<AuthorizeAttribute>());
    }

    [Fact]
    public void WebOnlyResourceSetting_RequiresSystemAdmin()
    {
        var action = GetAction<ResourcesController>(nameof(ResourcesController.SetWebOnly));
        var authorization = Assert.IsType<AuthorizeAttribute>(action.GetCustomAttribute<AuthorizeAttribute>());

        Assert.Equal(Roles.Admin, authorization.Roles);
    }

    [Fact]
    public void PublicProfiles_RequireAuthentication()
    {
        var action = GetAction<ProfilesController>(nameof(ProfilesController.Get));

        Assert.NotNull(action.GetCustomAttribute<AuthorizeAttribute>());
        Assert.Null(action.GetCustomAttribute<AllowAnonymousAttribute>());
    }

    [Fact]
    public void PublicUserReferences_ExposeAuthorIdsForProfileLinks()
    {
        Assert.NotNull(typeof(FeedbackEntry).GetProperty(nameof(FeedbackEntry.AuthorId)));
        Assert.NotNull(typeof(ResourceQuestionItem).GetProperty(nameof(ResourceQuestionItem.AuthorId)));
        Assert.NotNull(typeof(ResourceAnswerItem).GetProperty(nameof(ResourceAnswerItem.AuthorId)));
    }

    [Fact]
    public void Controllers_DoNotDependDirectlyOnTheDatabaseContext()
    {
        var controllers = typeof(AuthController).Assembly.GetTypes()
            .Where(type => type.Namespace == typeof(AuthController).Namespace && type.Name.EndsWith("Controller", StringComparison.Ordinal));
        var offenders = controllers.Where(type => type.GetConstructors()
            .SelectMany(constructor => constructor.GetParameters())
            .Any(parameter => parameter.ParameterType == typeof(AppDbContext)))
            .Select(type => type.Name)
            .ToArray();

        Assert.Empty(offenders);
    }

    private static MethodInfo GetAction<TController>(string name) =>
        typeof(TController).GetMethod(name, BindingFlags.Instance | BindingFlags.Public)
        ?? throw new InvalidOperationException($"Action {typeof(TController).Name}.{name} was not found.");
}
