# Build from the repository root:  docker build -f tools/MockPim/Dockerfile -t mock-pim .

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY tools/MockPim/MockPim.csproj tools/MockPim/
RUN dotnet restore tools/MockPim/MockPim.csproj
COPY tools/MockPim/ tools/MockPim/
RUN dotnet publish tools/MockPim/MockPim.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled AS runtime
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "MockPim.dll"]
