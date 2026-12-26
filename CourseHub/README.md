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

When `Database:AutoMigrate` is enabled, startup applies migrations, seeds Identity roles, and synchronizes the curriculum: General plus CS, AI, IS, and NT; 71 subjects and their specialization links. The 26 first- and second-year common subjects belong to General. Elective and project course codes listed in the curriculum manifest are removed along with associated resource records and stored files. Swagger is enabled in Development. Storage is created in `src/CourseHub.API/storage`, outside `wwwroot`.

## Cohort administrators

The system administrator creates cohort administrators through `POST /api/admin/cohort-admins`. Their API role is scoped as `CohortAdmin` while the profile displays `Admin`. Cohort administrators can list students and activate/deactivate accounts only within their `EnrollmentYear`; they can upload and delete resources only for subjects at the cohort's current suggested level. The suggested level advances each September based on enrollment year. System-wide subject and specialization management remains limited to the system administrator.
## Database migrations

```powershell
dotnet ef migrations add <Name> -p src/CourseHub.DAL -s src/CourseHub.API/CourseHub.API.csproj -o Migrations
dotnet ef database update -p src/CourseHub.DAL -s src/CourseHub.API/CourseHub.API.csproj
```

The refresh token hash and expiry are saved through ASP.NET Identity's built-in `UserTokens` table. There is no custom refresh token entity or table.

## Configuration

Use User Secrets for local development and environment variables or deployment secrets outside Development. Common settings use ASP.NET configuration names such as `ConnectionStrings__DefaultConnection`, `Jwt__Key`, `SeedAdmin__Email`, and `SeedAdmin__Password`. Set `Cors__AllowedOrigins__0` when the frontend origin is known; cross-origin requests are denied when the list is empty.

Google sign-in uses Google Identity Services. Create a **Web application** OAuth client in Google Cloud, add the deployed GitHub Pages URL and local development origin to Authorized JavaScript origins, then set the same public client ID in the frontend (`window.CH_GOOGLE_CLIENT_ID`) and backend (`Google__ClientId`). The API validates the Google ID token's signature and audience. New students complete their student code, enrollment year, and specialization after choosing Google. No Google client secret is used in this ID-token flow.

Email-and-password registration requires SMTP delivery. Configure `Email__SmtpHost`, `Email__Port`, `Email__Username`, `Email__Password`, `Email__FromAddress`, and `Email__FromName` in local User Secrets or the hosting provider's environment variables; `Email__EnableSsl` defaults to `true`. Never commit SMTP credentials. The API sends a 6-digit code valid for 10 minutes, limits attempts, and blocks password login until the address is verified. Successful verification signs the user in.




## API documentation

Import the OpenAPI contract into Apidog and read the frontend integration guide: [Apidog documentation](docs/apidog/README.md) | [OpenAPI specification](docs/apidog/openapi.yaml).

## Docker and deployment

MonsterASP.NET hosts ASP.NET Core applications on IIS and does not run Docker containers. The Dockerfile and Compose file in this repository support local development and CI image validation; production deployment uploads the regular ASP.NET publish output through WebDeploy.

For local Docker use, copy `.env.example` to `.env`, replace the placeholders with local development values, then run:

```powershell
docker compose up --build
```

The API listens on `http://localhost:8080`. Docker Compose keeps uploaded files in a named volume. `.env` is ignored by Git.

### MonsterASP setup

The deployment workflow is `.github/workflows/deploy-monsterasp.yml`. It runs on pushes to `Develop` and can also be started manually from GitHub Actions. It restores, builds, runs the solution tests, builds the Docker image for validation, publishes `src/CourseHub.API/CourseHub.API.csproj`, then deploys the published output to the MonsterASP IIS website using WebDeploy.

In GitHub, open **Repository → Settings → Secrets and variables → Actions → New repository secret** and create:

- `MONSTERASP_PUBLISH_PROFILE`: paste the full contents of the `.publishSettings` file downloaded from the MonsterASP **Deploy → Visual Studio access** card. Do not commit the profile file or paste its contents into issues, chat, or source files.

Set the application configuration in MonsterASP **Website → Scripting → Environment variables**. The SQL Server database configured for this site is `db88049` on `db88049.databaseasp.net`; set `ConnectionStrings__DefaultConnection` to the Local Access connection string using the database password from your password manager. Also configure `ASPNETCORE_ENVIRONMENT=Production`, `Jwt__Key`, `SeedAdmin__Email`, `SeedAdmin__Password`, and `SeedAdmin__FullName`. For email OTP, configure `Email__SmtpHost`, `Email__Port`, `Email__Username`, `Email__Password`, `Email__FromAddress`, and `Email__FromName` here. Set `Database__AutoMigrate=true` for the first startup when applying the existing EF Core migration, then set it to `false` after the database is initialized. Set `Cors__AllowedOrigins__0` to the deployed frontend origin when known.

The AI Assistant uses Gemini with a separate `systemInstruction` and requires structured `{ inScope, answer }` output. It only handles tasks grounded in the uploaded file. When asked to solve an exam, it answers all required questions in order, follows constraints such as “answer only two,” and includes complete code or text diagrams required by a specific question. It refuses unrelated code and full websites, apps, or projects. Preset actions use a server-validated enum, while optional free text is limited to 500 characters. The server chooses from its fast-model fallback list and advances to the next model after a Gemini 429 quota response; users cannot choose or override the model. File content is treated as untrusted data. The endpoint validates supported file types and signatures, limits uploads to 10 MiB and PDFs to 100 pages by default, and applies configurable per-account hourly and daily request limits. Model output is sanitized in the frontend; external links and images from the answer are not rendered. Set `AiAssistant__ApiKey` as a MonsterASP environment variable (never commit the key). For local development, use .NET User Secrets: `dotnet user-secrets set "AiAssistant:ApiKey" "YOUR_GEMINI_API_KEY" --project src/CourseHub.API/CourseHub.API.csproj`. Legacy `.doc` files are not supported.

Never put the SQL password, JWT signing key, or administrator password in GitHub or a committed appsettings file. The database Local Access hostname is intended for the hosted website; do not use it from GitHub-hosted runners. After the required secrets and website environment variables are set, pushing to `Develop` starts deployment to `https://coursehub-app.runasp.net`.
