using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;

namespace Bakery.Tests.Api;

/// <summary>
/// Boots the real API in memory (routing, authentication, EF Core with a temporary
/// SQLite file) and checks which endpoints the admin API key protects.
/// </summary>
[TestClass]
public sealed class AdminApiKeyTests : IDisposable
{
    private const string AdminKey = "test-admin-key";
    private readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"bakery-test-{Guid.NewGuid():N}.db");
    private readonly List<IDisposable> _disposables = [];

    public void Dispose()
    {
        foreach (var d in _disposables) d.Dispose();
        SqliteConnection.ClearAllPools(); // release the file so it can be deleted
        File.Delete(_databasePath);
    }

    private HttpClient CreateClient(string? configuredKey = AdminKey)
    {
        var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:Bakery", $"Data Source={_databasePath}");
            builder.UseSetting("Database:MigrateOnStartup", "true");
            builder.UseSetting("AdminApi:Key", configuredKey ?? string.Empty);
            // Required settings for the PIM/DAM clients; no calls are made in these tests.
            builder.UseSetting("Pim:ClientSecret", "unused");
            builder.UseSetting("Dam:ApiKey", "unused");
        });
        _disposables.Add(factory);
        return factory.CreateClient();
    }

    private static HttpRequestMessage CreateProduct(string? apiKey)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/products")
        {
            Content = JsonContent.Create(new { sku = "TEST-ROLL", name = "Test Roll", unitPrice = 1.50m }),
        };
        if (apiKey is not null) request.Headers.Add("X-Api-Key", apiKey);
        return request;
    }

    [TestMethod]
    public async Task Browsing_IsPublic()
    {
        var response = await CreateClient().GetAsync("/api/products");

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
    }

    [TestMethod]
    public async Task Quoting_IsPublic()
    {
        var response = await CreateClient().PostAsJsonAsync("/api/orders/quote",
            new { lines = new[] { new { sku = "BREAD-LOAF", quantity = 3 } } });

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
    }

    [TestMethod]
    public async Task CreatingAProduct_WithoutKey_Returns401WithProblemDetails()
    {
        var response = await CreateClient().SendAsync(CreateProduct(apiKey: null));

        Assert.AreEqual(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.AreEqual("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [TestMethod]
    public async Task CreatingAProduct_WithWrongKey_Returns401()
    {
        var response = await CreateClient().SendAsync(CreateProduct(apiKey: "wrong-key"));

        Assert.AreEqual(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [TestMethod]
    public async Task CreatingAProduct_WithKey_Succeeds()
    {
        var response = await CreateClient().SendAsync(CreateProduct(apiKey: AdminKey));

        Assert.AreEqual(HttpStatusCode.Created, response.StatusCode);
    }

    [TestMethod]
    public async Task DeletingAProduct_WithoutKey_Returns401_AndKeepsIt()
    {
        var client = CreateClient();

        var delete = await client.DeleteAsync("/api/products/BREAD-LOAF");
        var stillThere = await client.GetAsync("/api/products/BREAD-LOAF");

        Assert.AreEqual(HttpStatusCode.Unauthorized, delete.StatusCode);
        Assert.AreEqual(HttpStatusCode.OK, stillThere.StatusCode);
    }

    [TestMethod]
    public async Task PimSync_WithoutKey_Returns401()
    {
        var response = await CreateClient().PostAsync("/api/admin/pim-sync", content: null);

        Assert.AreEqual(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [TestMethod]
    public async Task WhenNoKeyIsConfigured_ProtectedEndpointsRejectEveryone()
    {
        // Fail closed: a missing server key must never mean "no key needed".
        var client = CreateClient(configuredKey: null);

        var withAnyKey = await client.SendAsync(CreateProduct(apiKey: "anything"));
        var withEmptyKey = await client.SendAsync(CreateProduct(apiKey: ""));

        Assert.AreEqual(HttpStatusCode.Unauthorized, withAnyKey.StatusCode);
        Assert.AreEqual(HttpStatusCode.Unauthorized, withEmptyKey.StatusCode);
    }

    [TestMethod]
    public async Task OpenApiDocument_DescribesTheApiKey()
    {
        var client = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:Bakery", $"Data Source={_databasePath}");
            builder.UseSetting("ApiDocs:Enabled", "true");
            builder.UseSetting("Pim:ClientSecret", "unused");
            builder.UseSetting("Dam:ApiKey", "unused");
        });
        _disposables.Add(client);

        var json = await client.CreateClient().GetStringAsync("/openapi/v1.json");

        StringAssert.Contains(json, "\"X-Api-Key\"");
        StringAssert.Contains(json, "\"securitySchemes\"");
    }
}
