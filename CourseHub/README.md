# CourseHub Backend

ASP.NET Core Web API backend on .NET 8 with ASP.NET Core Identity, JWT access tokens, SQL Server, EF Core, and local private PDF storage.

## Requirements

- .NET 8 SDK
- SQL Server
- Windows authentication or a SQL Server connection string

## Configure local secrets

The repository contains no connection strings, JWT keys, or administrator passwords. Set them with User Secrets from this directory:

```powershell
dotnet user-secrets init --project src/CourseHub.API/CourseHub.API.csproj
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=YOUR_SQL_SERVER;Database=CourseHub;Trusted_Connection=True;TrustServerCertificate=True" --project src/CourseHub.API/CourseHub.API.csproj
dotnet user-secrets set "Jwt:Key" "REPLACE_WITH_A_RANDOM_KEY_AT_LEAST_32_BYTES_LONG" --project src/CourseHub.API/CourseHub.API.csproj
dotnet user-secrets set "SeedAdmin:Email" "YOUR_ADMIN_EMAIL" --project src/CourseHub.API/CourseHub.API.csproj
dotnet user-secrets set "SeedAdmin:Password" "YOUR_STRONG_ADMIN_PASSWORD" --project src/CourseHub.API/CourseHub.API.csproj
```

The password is not stored in source control. The development seeder accepts the configured development password; non-development seeding enforces Identity's password rules and rejects the documented weak default.

## Run

```powershell
dotnet restore CourseHub.sln
dotnet build CourseHub.sln
dotnet run --project src/CourseHub.API/CourseHub.API.csproj
```

Development automatically applies migrations, seeds the Identity roles, and loads the provided curriculum (4 specializations, 89 subjects, and their links) when `Database:AutoMigrate` is enabled. Seeding inserts only missing rows. Swagger is enabled in Development. Storage is created in `src/CourseHub.API/storage`, outside `wwwroot`.

## Database migrations

```powershell
dotnet ef migrations add <Name> -p src/CourseHub.DAL -s src/CourseHub.API/CourseHub.API.csproj -o Migrations
dotnet ef database update -p src/CourseHub.DAL -s src/CourseHub.API/CourseHub.API.csproj
```

The refresh token hash and expiry are saved through ASP.NET Identity's built-in `UserTokens` table. There is no custom refresh token entity or table.

## Configuration

Use User Secrets for local development and environment variables or deployment secrets outside Development. Common settings use ASP.NET configuration names such as `ConnectionStrings__DefaultConnection`, `Jwt__Key`, `SeedAdmin__Email`, and `SeedAdmin__Password`. Set `Cors__AllowedOrigins__0` when the frontend origin is known; cross-origin requests are denied when the list is empty.




## API documentation

Import the OpenAPI contract into Apidog and read the frontend integration guide: [Apidog documentation](docs/apidog/README.md) | [OpenAPI specification](docs/apidog/openapi.yaml).

