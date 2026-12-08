using Bakery.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Bakery.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Registers everything this project provides with the app's dependency-injection
    /// container, so Program.cs only needs one line: builder.Services.AddInfrastructure(...).
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Bakery")
            ?? throw new InvalidOperationException("Connection string 'Bakery' is missing from configuration.");

        services.AddDbContext<BakeryDbContext>(options => options.UseSqlite(connectionString));

        return services;
    }
}
