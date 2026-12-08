using System.Runtime.CompilerServices;
using System.Text.Json;
using Bakery.Infrastructure.Pim;

namespace Bakery.Tests.Pim;

/// <summary>Builds PIM products from Akeneo-format JSON, the same way the real client receives them.</summary>
internal static class PimTestData
{
    public static PimProduct Product(
        string sku, string? name = "Test Product", string? price = "4.00", string currency = "USD",
        bool enabled = true, string? image = null, string? description = null, string? nameEs = null)
    {
        var values = new Dictionary<string, object>();
        var names = new List<object>();
        if (name is not null) names.Add(new { locale = "en_US", scope = (string?)null, data = name });
        if (nameEs is not null) names.Add(new { locale = "es_MX", scope = (string?)null, data = nameEs });
        if (names.Count > 0) values["name"] = names;
        if (description is not null) values["description"] = new[] { new { locale = "en_US", scope = "ecommerce", data = description } };
        if (price is not null) values["price"] = new[] { new { locale = (string?)null, scope = (string?)null, data = new[] { new { amount = price, currency } } } };
        if (image is not null) values["main_image"] = new[] { new { locale = (string?)null, scope = (string?)null, data = image } };

        var json = JsonSerializer.Serialize(new { identifier = sku, enabled, updated = "2026-11-01T12:00:00+00:00", values });
        return JsonSerializer.Deserialize<PimProduct>(json)!;
    }
}

internal sealed class FakePimClient : IPimClient
{
    public List<PimProduct> Products { get; } = [];
    public DateTimeOffset? LastUpdatedSince { get; private set; }
    public bool FailAfterFirst { get; set; }

    public async IAsyncEnumerable<PimProduct> GetProductsAsync(DateTimeOffset? updatedSince, [EnumeratorCancellation] CancellationToken ct = default)
    {
        LastUpdatedSince = updatedSince;
        for (int i = 0; i < Products.Count; i++)
        {
            if (FailAfterFirst && i == 1)
                throw new Bakery.Core.ExternalServiceException("PIM", "connection lost");
            await Task.Yield();
            yield return Products[i];
        }
    }
}

internal sealed class FakeDamClient : IDamClient
{
    public HashSet<string> Known { get; } = [];
    public int Calls { get; private set; }

    public Task<string?> GetAssetUrlAsync(string assetCode, CancellationToken ct = default)
    {
        Calls++;
        return Task.FromResult(Known.Contains(assetCode) ? $"https://images.test/{assetCode}.jpg" : null);
    }
}
