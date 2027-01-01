using CourseHub.BLL.Abstractions;
using CourseHub.BLL.Services;
using CourseHub.BLL.Validators;
using CourseHub.BLL.DTOs.Auth;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace CourseHub.BLL;

public static class DependencyInjection
{
    public static IServiceCollection AddBusinessLogic(this IServiceCollection services)
    {
        services.AddScoped<IValidator<RegisterRequest>, RegisterRequestValidator>();
        services.AddScoped<IValidator<LoginRequest>, LoginRequestValidator>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddSingleton<RefreshTokenProtector>();
        services.AddScoped<IAdminService, AdminService>();
        services.AddScoped<IProfileService, ProfileService>();
        services.AddScoped<ISpecializationService, SpecializationService>();
        services.AddScoped<ISubjectService, SubjectService>();
        services.AddScoped<IResourceService, ResourceService>();
        services.AddScoped<IFileTypeService, FileTypeService>();
        services.AddSingleton(TimeProvider.System);
        return services;
    }
}



