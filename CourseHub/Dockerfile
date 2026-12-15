FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src

COPY global.json Directory.Build.props CourseHub.sln ./
COPY src/CourseHub.Domain/CourseHub.Domain.csproj src/CourseHub.Domain/
COPY src/CourseHub.BLL/CourseHub.BLL.csproj src/CourseHub.BLL/
COPY src/CourseHub.DAL/CourseHub.DAL.csproj src/CourseHub.DAL/
COPY src/CourseHub.API/CourseHub.API.csproj src/CourseHub.API/

RUN dotnet restore src/CourseHub.API/CourseHub.API.csproj

COPY . .
RUN dotnet publish src/CourseHub.API/CourseHub.API.csproj \
    --configuration Release \
    --no-restore \
    --output /app/publish \
    /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS final
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080

COPY --from=build /app/publish .
RUN mkdir -p /app/storage /app/logs \
    && chown -R ${APP_UID}:${APP_UID} /app
USER ${APP_UID}

ENTRYPOINT ["dotnet", "CourseHub.API.dll"]
