using CourseHub.BLL;
using CourseHub.BLL.Abstractions;
using CourseHub.BLL.Options;
using CourseHub.Common;
using CourseHub.DAL;
using CourseHub.DAL.Seeding;
using CourseHub.Domain.Constants;
using CourseHub.Domain.Entities;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Serilog;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;

namespace CourseHub;

public sealed class Program
{
    internal static string GetRateLimitPolicyName(HttpContext context)
    {
        var endpointPolicies = context.GetEndpoint()?.Metadata
            .GetOrderedMetadata<EnableRateLimitingAttribute>()
            .Select(attribute => attribute.PolicyName)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Distinct(StringComparer.Ordinal)
            .ToArray() ?? [];
        var hasAiDailyLimiter = context.Request.Path.StartsWithSegments("/api/ai-assistant", StringComparison.OrdinalIgnoreCase);

        if (hasAiDailyLimiter && endpointPolicies.Length > 0)
            return $"global:ai-daily; endpoint:{string.Join(',', endpointPolicies)}";
        if (hasAiDailyLimiter) return "global:ai-daily";
        if (endpointPolicies.Length > 0) return string.Join(',', endpointPolicies);
        return "unknown";
    }

    public static async Task Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        var logPath = Path.Combine(builder.Environment.ContentRootPath, "logs");
        Directory.CreateDirectory(logPath);
        var storageSetting = builder.Configuration["Storage:RootPath"] ?? "storage";
        var storagePath = Path.IsPathRooted(storageSetting) ? storageSetting : Path.Combine(builder.Environment.ContentRootPath, storageSetting);
        try
        {
            Directory.CreateDirectory(storagePath);
            var probe = Path.Combine(storagePath, $".startup-probe-{Guid.NewGuid():N}");
            await File.WriteAllTextAsync(probe, "ok");
            File.Delete(probe);
            var storageBytes = Directory.EnumerateFiles(storagePath, "*", SearchOption.AllDirectories).Sum(path => new FileInfo(path).Length);
            Console.WriteLine($"Storage is writable; current size is {storageBytes} bytes.");
        }
        catch (Exception ex) { Console.Error.WriteLine($"Storage startup check failed: {ex.GetType().Name}"); }
        builder.Host.UseSerilog((context, services, logger) => logger
            .ReadFrom.Configuration(context.Configuration).ReadFrom.Services(services).Enrich.FromLogContext()
            .MinimumLevel.Is(Serilog.Events.LogEventLevel.Error)
            .WriteTo.Console()
            // اللوجات المهمة بس، وامسح القديم بعد ٣ أيام.
            .WriteTo.File("logs/log-.txt", rollingInterval: RollingInterval.Day, retainedFileCountLimit: null, retainedFileTimeLimit: TimeSpan.FromDays(3), fileSizeLimitBytes: 10 * 1024 * 1024, rollOnFileSizeLimit: true));

        builder.Services.Configure<SeedAdminOptions>(builder.Configuration.GetSection(SeedAdminOptions.SectionName));
        builder.Services.AddOptions<JwtOptions>().BindConfiguration(JwtOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        builder.Services.AddBusinessLogic();
        builder.Services.AddDataAccess(builder.Configuration, builder.Environment);
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddScoped<ICurrentUser, CourseHub.Services.CurrentUser>();
        builder.Services.AddScoped<CourseHub.Services.ResourceChangeQueue>();
        builder.Services.AddScoped<CourseHub.Services.ProfileChangeService>();
        builder.Services.AddScoped<CourseHub.Services.NotificationService>();
        builder.Services.AddScoped<CourseHub.Services.AuditLogQueryService>();
        builder.Services.AddScoped<CourseHub.Services.LeaderboardQueryService>();
        builder.Services.AddScoped<CourseHub.Services.NotificationQueryService>();
        builder.Services.AddScoped<CourseHub.Services.ResourceQuestionService>();
        builder.Services.AddScoped<CourseHub.Services.ResourceReportService>();
        builder.Services.AddScoped<CourseHub.Services.SiteAnalyticsService>();
        builder.Services.AddSingleton<CourseHub.Services.INotificationEmailQueue, CourseHub.Services.NotificationEmailQueue>();
        builder.Services.AddHostedService<CourseHub.Services.NotificationEmailWorker>();
        builder.Services.AddHostedService<CourseHub.Services.InactivityEmailReminderService>();
        builder.Services.AddScoped<ITokenService, CourseHub.Services.JwtTokenService>();
        builder.Services.AddScoped<IEmailSender, CourseHub.Services.SmtpEmailSender>();
        builder.Services.AddHttpClient<CourseHub.Services.GeminiAiService>(client =>
            client.Timeout = TimeSpan.FromSeconds(Math.Clamp(builder.Configuration.GetValue("AiAssistant:TimeoutSeconds", 90), 10, 180)));

        builder.Services.AddIdentityCore<ApplicationUser>(options =>
        {
            options.User.RequireUniqueEmail = true;
            options.Password.RequiredLength = 8;
            options.Password.RequireUppercase = true;
            options.Password.RequireLowercase = true;
            options.Password.RequireDigit = true;
            options.Password.RequireNonAlphanumeric = false;
            options.Lockout.MaxFailedAccessAttempts = 5;
            options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            options.Lockout.AllowedForNewUsers = true;
        }).AddRoles<IdentityRole>().AddEntityFrameworkStores<AppDbContext>().AddSignInManager().AddDefaultTokenProviders();

        var jwt = builder.Configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>() ?? new JwtOptions();
        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
        {
            options.MapInboundClaims = false;
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = jwt.Issuer,
                ValidateAudience = true,
                ValidAudience = jwt.Audience,
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Key)),
                ValidateLifetime = true,
                ClockSkew = TimeSpan.FromSeconds(30),
                RoleClaimType = "role",
                NameClaimType = "name"
            };
            options.Events = new JwtBearerEvents
            {
                OnTokenValidated = async context =>
                {
                    var userId = context.Principal?.FindFirst("sub")?.Value;
                    var tokenStamp = context.Principal?.FindFirst("sst")?.Value;
                    if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(tokenStamp))
                    {
                        context.Fail("The session is no longer valid.");
                        return;
                    }

                    var db = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
                    var account = await db.Users.AsNoTracking()
                        .Where(user => user.Id == userId)
                        .Select(user => new { user.IsActive, user.IsBanned, user.SecurityStamp })
                        .SingleOrDefaultAsync(context.HttpContext.RequestAborted);
                    if (account is null || !account.IsActive || account.IsBanned || !string.Equals(account.SecurityStamp, tokenStamp, StringComparison.Ordinal))
                        context.Fail("The session is no longer valid.");
                },
                OnChallenge = async context =>
                {
                    context.HandleResponse(); context.Response.StatusCode = 401; context.Response.ContentType = "application/json";
                    await context.Response.WriteAsJsonAsync(new ApiResponse<object>(false, null, new ApiError("unauthorized", "Authentication is required."), context.HttpContext.TraceIdentifier));
                },
                OnForbidden = async context =>
                {
                    context.Response.StatusCode = 403; context.Response.ContentType = "application/json";
                    await context.Response.WriteAsJsonAsync(new ApiResponse<object>(false, null, new ApiError("forbidden", "You are not allowed to perform this action."), context.HttpContext.TraceIdentifier));
                }
            };
        });
        builder.Services.AddAuthorization(options =>
        {
            options.FallbackPolicy = new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
            options.AddPolicy("StudentOnly", p => p.RequireRole(Roles.Student));
            options.AddPolicy("AdminOnly", p => p.RequireRole(Roles.Admin));
            options.AddPolicy("CohortManagement", p => p.RequireRole(Roles.Admin, Roles.CohortAdmin));
        });
        builder.Services.AddRateLimiter(options =>
        {
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
            {
                if (!context.Request.Path.StartsWithSegments("/api/ai-assistant", StringComparison.OrdinalIgnoreCase))
                    return RateLimitPartition.GetNoLimiter("non-ai-endpoint");
                var userId = context.User.FindFirst("sub")?.Value ?? "unknown";
                return RateLimitPartition.GetFixedWindowLimiter($"ai-daily:{userId}", _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = Math.Clamp(builder.Configuration.GetValue("AiAssistant:RequestsPerDay", 50), 1, 10000),
                    Window = TimeSpan.FromDays(1), QueueLimit = 0, AutoReplenishment = true
                });
            });
            options.AddPolicy("auth", context => RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
            options.AddPolicy("upload", context => RateLimitPartition.GetFixedWindowLimiter(context.User.FindFirst("sub")?.Value ?? context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromHours(1), QueueLimit = 0 }));
            options.AddPolicy("contact", context => RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromHours(1), QueueLimit = 0 }));
            options.AddPolicy("ai-assistant", context => RateLimitPartition.GetFixedWindowLimiter(context.User.FindFirst("sub")?.Value ?? "unknown", _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = Math.Clamp(builder.Configuration.GetValue("AiAssistant:RequestsPerHour", 10), 1, 1000),
                Window = TimeSpan.FromHours(1), QueueLimit = 0, AutoReplenishment = true
            }));
            options.OnRejected = async (context, ct) =>
            {
                var userId = context.HttpContext.User.FindFirst("sub")?.Value ?? "unknown";
                var policy = GetRateLimitPolicyName(context.HttpContext);
                context.HttpContext.RequestServices.GetRequiredService<ILogger<Program>>()
                    .LogWarning("Request rate limited by {Policy} for user {UserId} at path {Path}.",
                        policy, userId, context.HttpContext.Request.Path);
                context.HttpContext.Response.StatusCode = 429; context.HttpContext.Response.ContentType = "application/json";
                await context.HttpContext.Response.WriteAsJsonAsync(new ApiResponse<object>(false, null, new ApiError("rate_limited", "Too many requests."), context.HttpContext.TraceIdentifier), ct);
            };
        });
        var origins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
        if (origins.Length == 0) Log.Information("CORS has no allowed origins configured");
        builder.Services.AddCors(options => options.AddPolicy("frontend", policy =>
        {
            if (origins.Length > 0) policy.WithOrigins(origins).AllowCredentials().WithMethods("GET", "POST", "PUT", "DELETE", "OPTIONS").WithHeaders("Authorization", "Content-Type").WithExposedHeaders("Content-Disposition");
        }));
        builder.Services.Configure<Microsoft.AspNetCore.Http.Features.FormOptions>(options => options.MultipartBodyLengthLimit = Limits.MaxUploadRequestSizeBytes);
        builder.Services.Configure<Microsoft.AspNetCore.Builder.IISServerOptions>(options => options.MaxRequestBodySize = Limits.MaxUploadRequestSizeBytes);
        builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = Limits.MaxUploadRequestSizeBytes);
        builder.Services.AddControllers().AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
        builder.Services.Configure<ApiBehaviorOptions>(options => options.InvalidModelStateResponseFactory = context =>
        {
            var details = context.ModelState.Where(x => x.Value?.Errors.Count > 0).ToDictionary(x => (string.IsNullOrEmpty(x.Key) ? "request" : char.ToLowerInvariant(x.Key[0]) + x.Key[1..]), x => x.Value!.Errors.Select(e => string.IsNullOrWhiteSpace(e.ErrorMessage) ? "The value is invalid." : e.ErrorMessage).ToArray());
            return new BadRequestObjectResult(new ApiResponse<object>(false, null, new ApiError("validation_failed", "One or more validation errors occurred.", details), context.HttpContext.TraceIdentifier));
        });
        builder.Services.AddEndpointsApiExplorer();
        builder.Services.AddSwaggerGen(options =>
        {
            options.AddSecurityDefinition("Bearer", new Microsoft.OpenApi.Models.OpenApiSecurityScheme { Name = "Authorization", Type = Microsoft.OpenApi.Models.SecuritySchemeType.Http, Scheme = "bearer", BearerFormat = "JWT", In = Microsoft.OpenApi.Models.ParameterLocation.Header });
            options.AddSecurityRequirement(new Microsoft.OpenApi.Models.OpenApiSecurityRequirement
            {
                [new Microsoft.OpenApi.Models.OpenApiSecurityScheme { Reference = new Microsoft.OpenApi.Models.OpenApiReference { Type = Microsoft.OpenApi.Models.ReferenceType.SecurityScheme, Id = "Bearer" } }] = Array.Empty<string>()
            });
        });
        builder.Services.AddSingleton<GlobalExceptionHandler>();
        builder.Services.AddExceptionHandler(options => options.ExceptionHandler = async context =>
        {
            var exception = context.Features.Get<IExceptionHandlerFeature>()?.Error;
            if (exception is not null)
                await context.RequestServices.GetRequiredService<GlobalExceptionHandler>().TryHandleAsync(context, exception, context.RequestAborted);
        });

        var app = builder.Build();
        if (app.Configuration.GetValue<bool>("Database:AutoMigrate"))
        {
            await using var scope = app.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Database.MigrateAsync();
            await scope.ServiceProvider.GetRequiredService<DbSeeder>().SeedAsync();
            await scope.ServiceProvider.GetRequiredService<CurriculumSeeder>().SeedAsync();
        }
        app.UseExceptionHandler();
        app.UseStatusCodePages(async context =>
        {
            var status = context.HttpContext.Response.StatusCode;
            if (context.HttpContext.Response.HasStarted || status is not (404 or 413 or 415)) return;
            context.HttpContext.Response.ContentType = "application/json";
            var error = status switch
            {
                413 => new ApiError("file_too_large", "The request exceeds the allowed size."),
                415 => new ApiError("unsupported_file_type", "The request media type is not supported."),
                _ => new ApiError("not_found", "The requested endpoint was not found.")
            };
            await context.HttpContext.Response.WriteAsJsonAsync(new ApiResponse<object>(false, null, error, context.HttpContext.TraceIdentifier));
        });
        app.UseSerilogRequestLogging();
        app.Use(async (context, next) =>
        {
            context.Response.Headers["X-Content-Type-Options"] = "nosniff";
            context.Response.Headers["X-Frame-Options"] = "DENY";
            context.Response.Headers["Referrer-Policy"] = "no-referrer";
            await next();
        });
        if (!app.Environment.IsDevelopment()) app.UseHsts();
        app.UseHttpsRedirection(); app.UseCors("frontend");
        if (app.Configuration.GetValue<bool>("Swagger:Enabled")) { app.UseSwagger(); app.UseSwaggerUI(); }
        app.UseAuthentication(); app.UseAuthorization(); app.UseRateLimiter();
        app.UseMiddleware<CourseHub.Middleware.AuditLogMiddleware>();
        app.MapControllers();
        app.MapGet("/health", () => Results.Ok(new { status = "ok" })).AllowAnonymous();
        app.MapGet("/health/ready", async (AppDbContext db, IConfiguration config, CancellationToken ct) =>
        {
            try
            {
                if (!await db.Database.CanConnectAsync(ct)) return Results.StatusCode(503);
                var root = config["Storage:RootPath"] ?? "storage";
                var path = Path.IsPathRooted(root) ? root : Path.Combine(app.Environment.ContentRootPath, root);
                Directory.CreateDirectory(path);
                var probe = Path.Combine(path, $".probe-{Guid.NewGuid():N}");
                await File.WriteAllTextAsync(probe, "ok", ct); File.Delete(probe);
                return Results.Ok(new { status = "ready" });
            }
            catch (Exception ex)
            {
                app.Logger.LogError(ex, "Readiness check failed.");
                return Results.StatusCode(503);
            }
        }).AllowAnonymous();
        await app.RunAsync();
    }

}









