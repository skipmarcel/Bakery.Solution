using System.ComponentModel.DataAnnotations;
using Bakery.Core.Orders;
using Bakery.Core.Payments;
using Bakery.Infrastructure.Coin;
using Bakery.Core.Pricing;
using Bakery.Core.Products;
using Bakery.Infrastructure.Data;
using Bakery.Infrastructure.Pim;
using Bakery.Infrastructure.Pricing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Bakery.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Registers everything this project provides with the app's dependency-injection
    /// container, so Program.cs only needs one line: builder.Services.AddInfrastructure(...).
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        // ---- Database ----
        var connectionString = configuration.GetConnectionString("Bakery")
            ?? throw new InvalidOperationException("Connection string 'Bakery' is missing from configuration.");

        // Database:Provider picks the engine. Each provider keeps its migrations in its own
        // project, because migration code is specific to one database's SQL dialect.
        var provider = configuration["Database:Provider"] ?? "Sqlite";
        services.AddDbContext<BakeryDbContext>(options =>
        {
            switch (provider)
            {
                case "Sqlite":
                    options.UseSqlite(connectionString, sql => sql.MigrationsAssembly("Bakery.Migrations.Sqlite"));
                    break;
                case "SqlServer":
                    options.UseSqlServer(connectionString, sql =>
                    {
                        sql.MigrationsAssembly("Bakery.Migrations.SqlServer");
                        // Cloud databases have brief outages, and Azure SQL's free tier pauses when idle:
                        // retry transient connection errors instead of failing the request.
                        sql.EnableRetryOnFailure(maxRetryCount: 6, maxRetryDelay: TimeSpan.FromSeconds(30), errorNumbersToAdd: null);
                    });
                    break;
                default:
                    throw new InvalidOperationException($"Unknown Database:Provider '{provider}'. Use 'Sqlite' or 'SqlServer'.");
            }
        });
        services.AddScoped<IProductCatalog, EfProductCatalog>();

        // ---- Pricing ----
        services.AddOptions<PricingOptions>()
            .Bind(configuration.GetSection(PricingOptions.SectionName))
            .Validate(o => o.Promotions.All(IsValid), "Pricing:Promotions contains an invalid promotion (needs Sku, Buy >= 1, Free >= 1).")
            .ValidateOnStart(); // check when the app boots, not on the first order

        // Singleton: the rules don't change while the app runs, so build them once.
        services.AddSingleton(sp =>
        {
            var promotions = sp.GetRequiredService<IOptions<PricingOptions>>().Value.Promotions;
            var rules = promotions.Select(p => (IPricingRule)new BuyXGetYFreeRule(p.Sku, p.Buy, p.Free));
            return new PricingEngine(rules);
        });

        // Scoped: one per HTTP request, because it uses the (scoped) DbContext through IProductCatalog.
        services.AddScoped<CheckoutService>();
        services.AddSingleton(TimeProvider.System);

        // ---- Coin change-making service (HTTP) ----
        services.AddOptions<CoinOptions>()
            .Bind(configuration.GetSection(CoinOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddHttpClient<IChangeService, CoinApiClient>((sp, http) =>
            {
                var baseUrl = sp.GetRequiredService<IOptions<CoinOptions>>().Value.BaseUrl;
                http.BaseAddress = new Uri(baseUrl.TrimEnd('/') + "/");
            })
            // Retries with backoff, per-attempt and total timeouts, and a circuit breaker.
            // Retrying this POST is safe because calculating change has no side effects.
            .AddStandardResilienceHandler();

        // ---- PIM / DAM product sync ----
        services.AddOptions<PimOptions>()
            .Bind(configuration.GetSection(PimOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddOptions<DamOptions>()
            .Bind(configuration.GetSection(DamOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        static Uri BaseUri(string url) => new(url.TrimEnd('/') + "/");

        // Plain client used only to fetch OAuth tokens (it must not go through PimAuthHandler itself).
        services.AddHttpClient(PimTokenProvider.HttpClientName, (sp, http) =>
            http.BaseAddress = BaseUri(sp.GetRequiredService<IOptions<PimOptions>>().Value.BaseUrl));
        services.AddSingleton<PimTokenProvider>();
        services.AddTransient<PimAuthHandler>();

        services.AddHttpClient<IPimClient, PimClient>((sp, http) =>
                http.BaseAddress = BaseUri(sp.GetRequiredService<IOptions<PimOptions>>().Value.BaseUrl))
            .AddHttpMessageHandler<PimAuthHandler>() // adds the Bearer token to every request
            .AddStandardResilienceHandler();

        services.AddHttpClient<IDamClient, DamClient>((sp, http) =>
            {
                var dam = sp.GetRequiredService<IOptions<DamOptions>>().Value;
                http.BaseAddress = BaseUri(dam.BaseUrl);
                http.DefaultRequestHeaders.Add("X-Api-Key", dam.ApiKey);
            })
            .AddStandardResilienceHandler();

        services.AddSingleton<SyncGate>();
        services.AddScoped<ProductSyncService>();
        services.AddHostedService<PimSyncWorker>();

        return services;
    }

    private static bool IsValid(object o) =>
        Validator.TryValidateObject(o, new ValidationContext(o), null, validateAllProperties: true);
}
