using System.Text.Json;
using System.Text.Json.Serialization;

namespace Bakery.Infrastructure.Pim;

// C# shapes for the PIM's JSON (Akeneo REST API format). Only the fields we use are mapped.

public record PimTokenResponse(
    [property: JsonPropertyName("access_token")] string AccessToken,
    [property: JsonPropertyName("expires_in")] int ExpiresIn);

public record PimProductPage(
    [property: JsonPropertyName("_links")] PimLinks Links,
    [property: JsonPropertyName("_embedded")] PimEmbedded Embedded);

public record PimLinks([property: JsonPropertyName("next")] PimLink? Next);

public record PimLink([property: JsonPropertyName("href")] string Href);

public record PimEmbedded([property: JsonPropertyName("items")] List<PimProduct> Items);

public record PimProduct(
    [property: JsonPropertyName("identifier")] string Identifier,
    [property: JsonPropertyName("enabled")] bool Enabled,
    [property: JsonPropertyName("updated")] DateTimeOffset Updated,
    // Attribute code -> one value per locale/channel combination.
    [property: JsonPropertyName("values")] Dictionary<string, List<PimValue>> Values);

/// <summary>
/// One attribute value. `Data` varies by attribute type (text is a string, a price is
/// an array of {amount, currency}), so it's kept as raw JSON and read by the mapper.
/// </summary>
public record PimValue(
    [property: JsonPropertyName("locale")] string? Locale,
    [property: JsonPropertyName("scope")] string? Scope,
    [property: JsonPropertyName("data")] JsonElement Data);

public record DamAsset([property: JsonPropertyName("secure_url")] string SecureUrl);
