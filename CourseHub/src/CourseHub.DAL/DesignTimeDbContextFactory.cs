using System.Text.Json;
using System.Xml.Linq;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace CourseHub.DAL;

public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")
            ?? ReadUserSecretConnection()
            ?? ReadProductionConnection();

        if (string.IsNullOrWhiteSpace(connection))
            throw new InvalidOperationException(
                "ConnectionStrings:DefaultConnection was not found in appsettings.Production.json, environment variables, or User Secrets.");

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(connection)
            .Options;
        return new AppDbContext(options);
    }

    private static string? ReadProductionConnection()
    {
        var apiProject = FindApiProject();
        if (apiProject is null) return null;

        var productionSettings = Path.Combine(Path.GetDirectoryName(apiProject)!, "appsettings.Production.json");
        if (!File.Exists(productionSettings)) return null;

        using var document = JsonDocument.Parse(File.ReadAllText(productionSettings));
        if (!document.RootElement.TryGetProperty("ConnectionStrings", out var connections)) return null;
        return connections.TryGetProperty("DefaultConnection", out var value) ? value.GetString() : null;
    }

    private static string? ReadUserSecretConnection()
    {
        var apiProject = FindApiProject();
        if (apiProject is null) return null;

        var id = XDocument.Load(apiProject).Descendants()
            .FirstOrDefault(x => x.Name.LocalName == "UserSecretsId")?.Value;
        if (string.IsNullOrWhiteSpace(id)) return null;

        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var secretsFile = Path.Combine(appData, "Microsoft", "UserSecrets", id, "secrets.json");
        if (!File.Exists(secretsFile)) return null;

        using var document = JsonDocument.Parse(File.ReadAllText(secretsFile));
        if (!document.RootElement.TryGetProperty("ConnectionStrings", out var connections)) return null;
        return connections.TryGetProperty("DefaultConnection", out var value) ? value.GetString() : null;
    }

    private static string? FindApiProject()
    {
        for (var directory = new DirectoryInfo(Directory.GetCurrentDirectory()); directory is not null; directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, "src", "CourseHub.API", "CourseHub.API.csproj");
            if (File.Exists(candidate)) return candidate;
        }

        return null;
    }
}

