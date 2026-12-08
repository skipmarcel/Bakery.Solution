using Bakery.Api.ErrorHandling;
using Bakery.Api.Security;
using Microsoft.AspNetCore.Authentication;
using Bakery.Infrastructure;
using Bakery.Infrastructure.Data;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

// ---- Services: register what the app needs (dependency injection) ----
builder.Services.AddControllers();
builder.Services.AddOpenApi(options =>         // generates an OpenAPI (Swagger) description of the API
{
    // Describe the admin API key so the docs show which endpoints need it.
    options.AddDocumentTransformer<ApiKeyOpenApiTransformer>();
    options.AddOperationTransformer<ApiKeyOpenApiTransformer>();
});
builder.Services.AddProblemDetails();          // standard JSON error format (RFC 9457)
builder.Services.AddExceptionHandler<DomainExceptionHandler>();
builder.Services.AddInfrastructure(builder.Configuration);
// Admin API key: product edits and PIM sync need it; browsing and ordering don't.
builder.Services.Configure<AdminApiOptions>(builder.Configuration.GetSection(AdminApiOptions.SectionName));
builder.Services.AddAuthentication(ApiKeyAuthenticationHandler.SchemeName)
    .AddScheme<AuthenticationSchemeOptions, ApiKeyAuthenticationHandler>(ApiKeyAuthenticationHandler.SchemeName, null);
builder.Services.AddAuthorizationBuilder()
    .AddPolicy(ApiKeyAuthenticationHandler.AdminPolicy, policy => policy.RequireAuthenticatedUser());
builder.Services.AddHealthChecks()
    .AddDbContextCheck<BakeryDbContext>("database", tags: ["ready"]);

var app = builder.Build();

// ---- Middleware pipeline: every request passes through these, in order ----
app.UseExceptionHandler();
app.UseStatusCodePages(); // give bodiless errors like 401 a ProblemDetails body

// Interactive docs: always on in Development; elsewhere only if ApiDocs:Enabled is true
// (on for the public demo, so visitors can try the API in the browser).
if (app.Environment.IsDevelopment() || app.Configuration.GetValue<bool>("ApiDocs:Enabled"))
{
    app.MapOpenApi();              // /openapi/v1.json
    app.MapScalarApiReference();   // interactive API docs at /scalar
}

// Create/upgrade the database on startup: always in Development so `dotnet run` just works,
// and in containers when Database:MigrateOnStartup is true. (Larger teams often run
// migrations as a separate deployment step instead.)
if (app.Environment.IsDevelopment() || app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
{
    using var scope = app.Services.CreateScope();
    scope.ServiceProvider.GetRequiredService<BakeryDbContext>().Database.Migrate();
}

app.UseHttpsRedirection();
// The storefront: a static page in wwwroot that calls this API from the browser.
// UseDefaultFiles maps "/" to index.html; UseStaticFiles serves it. Same origin, so no CORS.
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

// Liveness: "is the process up?" Never touches the database, so frequent platform probes
// don't keep a serverless database awake (and burn its free monthly allowance).
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
// Readiness: also checks the database connection.
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") });

app.Run();

// Lets the integration test project reference this class to spin up the API in memory.
public partial class Program;
