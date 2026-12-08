# Build from the repository root:  docker build -f src/Bakery.Api/Dockerfile -t bakery-api .

# ---- Stage 1: build with the full .NET SDK ----
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Copy only the project files first and restore packages. Docker caches this layer,
# so code-only changes don't re-download every NuGet package.
COPY src/Bakery.Core/Bakery.Core.csproj src/Bakery.Core/
COPY src/Bakery.Infrastructure/Bakery.Infrastructure.csproj src/Bakery.Infrastructure/
COPY src/Bakery.Migrations.Sqlite/Bakery.Migrations.Sqlite.csproj src/Bakery.Migrations.Sqlite/
COPY src/Bakery.Migrations.SqlServer/Bakery.Migrations.SqlServer.csproj src/Bakery.Migrations.SqlServer/
COPY src/Bakery.Api/Bakery.Api.csproj src/Bakery.Api/
RUN dotnet restore src/Bakery.Api/Bakery.Api.csproj

# Now the source code, then publish a Release build.
COPY src/ src/
RUN dotnet publish src/Bakery.Api/Bakery.Api.csproj -c Release -o /app --no-restore

# ---- Stage 2: run on a minimal runtime image ----
# "Chiseled" images have no shell or package manager and run as a non-root user.
# The "-extra" variant adds ICU globalization libraries, which the SQL Server driver requires.
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled-extra AS runtime
WORKDIR /app
COPY --from=build /app .

ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "Bakery.Api.dll"]
