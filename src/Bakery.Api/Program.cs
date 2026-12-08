using Bakery.Api.ErrorHandling;
using Bakery.Infrastructure;
using Bakery.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

// ---- Services: register what the app needs (dependency injection) ----
builder.Services.AddControllers();
builder.Services.AddOpenApi();                 // generates an OpenAPI (Swagger) description of the API
builder.Services.AddProblemDetails();          // standard JSON error format (RFC 9457)
builder.Services.AddExceptionHandler<DomainExceptionHandler>();
builder.Services.AddInfrastructure(builder.Configuration);

var app = builder.Build();

// ---- Middleware pipeline: every request passes through these, in order ----
app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();              // /openapi/v1.json
    app.MapScalarApiReference();   // interactive API docs at /scalar

    // Create/upgrade the local database on startup so `dotnet run` just works.
    using var scope = app.Services.CreateScope();
    scope.ServiceProvider.GetRequiredService<BakeryDbContext>().Database.Migrate();
}

app.UseHttpsRedirection();
app.MapControllers();

app.Run();

// Lets the integration test project reference this class to spin up the API in memory.
public partial class Program;
