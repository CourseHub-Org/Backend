using System.Text.Json;
using System.Xml.Linq;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace CourseHub.DAL;

public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection") ?? ReadUserSecretConnection();
        connection ??= "Server=(localdb)\\MSSQLLocalDB;Database=CourseHub;Trusted_Connection=True;TrustServerCertificate=True";
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(connection).Options;
        return new AppDbContext(options);
    }

    private static string? ReadUserSecretConnection()
    {
        var apiProject = Path.Combine(Directory.GetCurrentDirectory(), "src", "CourseHub.API", "CourseHub.API.csproj");
        if (!File.Exists(apiProject)) return null;
        var id = XDocument.Load(apiProject).Descendants().FirstOrDefault(x => x.Name.LocalName == "UserSecretsId")?.Value;
        if (string.IsNullOrWhiteSpace(id)) return null;
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var secretsFile = Path.Combine(appData, "Microsoft", "UserSecrets", id, "secrets.json");
        if (!File.Exists(secretsFile)) return null;
        using var document = JsonDocument.Parse(File.ReadAllText(secretsFile));
        if (!document.RootElement.TryGetProperty("ConnectionStrings", out var connections)) return null;
        return connections.TryGetProperty("DefaultConnection", out var value) ? value.GetString() : null;
    }
}

