using System.Net;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Bakery.Core;
using Microsoft.Extensions.Options;

namespace Bakery.Infrastructure.Pim;

public interface IPimClient
{
    /// <summary>Streams every product, or only those changed after <paramref name="updatedSince"/>.</summary>
    IAsyncEnumerable<PimProduct> GetProductsAsync(DateTimeOffset? updatedSince, CancellationToken ct = default);
}

public interface IDamClient
{
    /// <summary>Returns the public URL for an asset code, or null if the DAM doesn't have it.</summary>
    Task<string?> GetAssetUrlAsync(string assetCode, CancellationToken ct = default);
}

/// <summary>Reads products from the PIM, following `_links.next` from page to page.</summary>
public class PimClient(HttpClient http, IOptions<PimOptions> options) : IPimClient
{
    public async IAsyncEnumerable<PimProduct> GetProductsAsync(DateTimeOffset? updatedSince, [EnumeratorCancellation] CancellationToken ct = default)
    {
        string? url = $"api/rest/v1/products?limit={options.Value.PageSize}";
        if (updatedSince is { } since)
        {
            // Akeneo's filter syntax: {"updated":[{"operator":">","value":"2026-12-01 00:00:00"}]} (UTC)
            var filter = JsonSerializer.Serialize(new Dictionary<string, object>
            {
                ["updated"] = new[] { new { @operator = ">", value = since.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss") } },
            });
            url += "&search=" + Uri.EscapeDataString(filter);
        }

        while (url is not null)
        {
            using var response = await http.GetAsync(url, ct);
            if (!response.IsSuccessStatusCode)
                throw new ExternalServiceException("PIM", $"product request returned HTTP {(int)response.StatusCode}.");

            var page = await response.Content.ReadFromJsonAsync<PimProductPage>(ct)
                ?? throw new ExternalServiceException("PIM", "returned an empty product page.");

            foreach (var product in page.Embedded.Items)
                yield return product; // hand each product to the caller as soon as it arrives

            url = page.Links.Next?.Href; // absolute URL; null on the last page
        }
    }
}

/// <summary>Looks up image URLs in the DAM. Authenticates with an API key header.</summary>
public class DamClient(HttpClient http) : IDamClient
{
    public async Task<string?> GetAssetUrlAsync(string assetCode, CancellationToken ct = default)
    {
        using var response = await http.GetAsync($"dam/v1/assets/{Uri.EscapeDataString(assetCode)}", ct);

        if (response.StatusCode == HttpStatusCode.NotFound)
            return null;
        if (!response.IsSuccessStatusCode)
            throw new ExternalServiceException("DAM", $"asset request returned HTTP {(int)response.StatusCode}.");

        var asset = await response.Content.ReadFromJsonAsync<DamAsset>(ct);
        return asset?.SecureUrl;
    }
}
