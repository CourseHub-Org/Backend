using CourseHub.BLL.Abstractions;
using CourseHub.BLL.Abstractions.Repositories;
using CourseHub.DAL.Repositories;
using CourseHub.DAL.Seeding;
using CourseHub.DAL.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace CourseHub.DAL;

public static class DependencyInjection
{
    public static IServiceCollection AddDataAccess(this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        var connection = configuration.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(connection)) throw new InvalidOperationException("ConnectionStrings:DefaultConnection must be configured.");
        services.AddDbContext<AppDbContext>(options => options.UseSqlServer(connection));
        services.AddScoped<DbSeeder>();
        services.AddScoped<CurriculumSeeder>();
        services.AddScoped<SpecializationRepository>();
        services.AddScoped<SubjectRepository>();
        services.AddScoped<ResourceRepository>();
        services.AddScoped<UserRepository>();
        services.AddScoped<PendingRegistrationRepository>();
        services.AddScoped<FileTypeRepository>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IResourceFeedbackStore, ResourceFeedbackStore>();
        services.AddSingleton<IFileStorage>(_ => new LocalFileStorage(environment.ContentRootPath, configuration["Storage:RootPath"] ?? "storage"));
        return services;
    }
}


