using CourseHub.BLL.Options;
using CourseHub.Domain.Constants;
using CourseHub.Domain.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CourseHub.DAL.Seeding;

public sealed class DbSeeder(
    AppDbContext db,
    RoleManager<IdentityRole> roles,
    UserManager<ApplicationUser> users,
    IPasswordHasher<ApplicationUser> hasher,
    IOptions<SeedAdminOptions> admin,
    IHostEnvironment environment,
    TimeProvider timeProvider,
    ILogger<DbSeeder> logger)
{
    public async Task SeedAsync(CancellationToken ct = default)
    {
        foreach (var name in new[] { Roles.Student, Roles.Graduated, Roles.Admin, Roles.CohortAdmin })
            if (!await roles.RoleExistsAsync(name))
            {
                var result = await roles.CreateAsync(new IdentityRole(name));
                if (!result.Succeeded) throw new InvalidOperationException($"Could not create role {name}.");
            }

        await SeedBuiltInFileTypesAsync(ct);

        var options = admin.Value;
        if (string.IsNullOrWhiteSpace(options.Email) || string.IsNullOrWhiteSpace(options.Password))
        {
            logger.LogWarning("Admin seed settings are empty; no admin account was created.");
            return;
        }
        var email = options.Email.Trim().ToLowerInvariant();
        if (await users.FindByEmailAsync(email) is not null) return;
        if (!environment.IsDevelopment() && options.Password == "admin@123")
        {
            logger.LogError("Refusing to seed the default development admin password outside Development.");
            return;
        }
        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            FullName = string.IsNullOrWhiteSpace(options.FullName) ? "System Administrator" : options.FullName.Trim(),
            IsActive = true,
            CreatedAt = timeProvider.GetUtcNow().UtcDateTime
        };
        IdentityResult created;
        if (environment.IsDevelopment())
        {
            user.PasswordHash = hasher.HashPassword(user, options.Password);
            created = await users.CreateAsync(user);
        }
        else created = await users.CreateAsync(user, options.Password);
        if (!created.Succeeded) throw new InvalidOperationException("Admin account seeding failed: " + string.Join("; ", created.Errors.Select(x => x.Code)));
        var assigned = await users.AddToRoleAsync(user, Roles.Admin);
        if (!assigned.Succeeded) throw new InvalidOperationException("Admin role assignment failed.");
        logger.LogInformation("Seeded administrator account {AdminEmail}", email);
    }

    private async Task SeedBuiltInFileTypesAsync(CancellationToken ct)
    {
        try
        {
            var existingCodes = await db.FileTypes
                .AsNoTracking()
                .Select(x => x.Code)
                .ToListAsync(ct);
            var existing = new HashSet<string>(existingCodes, StringComparer.OrdinalIgnoreCase);
            var added = false;
            foreach (var (code, label, sortOrder) in BuiltInFileTypes.All)
            {
                if (existing.Contains(code)) continue;
                db.FileTypes.Add(new FileType
                {
                    Code = code,
                    Label = label,
                    SortOrder = sortOrder,
                    IsActive = true,
                    IsBuiltIn = true,
                    IsAdminOnly = false
                });
                added = true;
            }
            if (added) await db.SaveChangesAsync(ct);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not seed built-in file types. Ensure the FileTypes EF Core migration has been applied.");
        }
    }
}
