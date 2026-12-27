using System.Reflection;
using CourseHub.Controllers;
using CourseHub.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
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

    private static MethodInfo GetAction<TController>(string name) =>
        typeof(TController).GetMethod(name, BindingFlags.Instance | BindingFlags.Public)
        ?? throw new InvalidOperationException($"Action {typeof(TController).Name}.{name} was not found.");
}
