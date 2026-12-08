using System.Globalization;
using System.Text.Json;

namespace Bakery.Infrastructure.Pim;

/// <summary>A PIM product translated into the fields Bakery cares about.</summary>
public record MappedProduct(string Sku, bool Enabled, string? Name, string? Description, decimal? Price, string? ImageCode);

/// <summary>
/// Translates Akeneo-format products into MappedProduct. Pure logic, no I/O, so it's easy to test.
/// Never throws on bad data: missing or malformed values come back as null for the sync to judge.
/// </summary>
public class PimProductMapper(string locale, string currency)
{
    public MappedProduct Map(PimProduct product) => new(
        Sku: product.Identifier.Trim().ToUpperInvariant(),
        Enabled: product.Enabled,
        Name: Text(product, "name"),
        Description: Text(product, "description"),
        Price: Price(product),
        ImageCode: Text(product, "main_image"));

    /// <summary>
    /// Picks the value for our locale, falling back to a locale-independent value.
    /// For scoped (per-channel) attributes any channel is accepted, preferring "ecommerce".
    /// </summary>
    private string? Text(PimProduct product, string attribute)
    {
        if (!product.Values.TryGetValue(attribute, out var values) || values.Count == 0)
            return null;

        var best = values
            .Where(v => v.Locale == locale || v.Locale is null)
            .OrderBy(v => v.Locale == locale ? 0 : 1)
            .ThenBy(v => v.Scope == "ecommerce" ? 0 : 1)
            .FirstOrDefault();

        return best is not null && best.Data.ValueKind == JsonValueKind.String
            ? best.Data.GetString()
            : null;
    }

    /// <summary>Price values look like data: [{ "amount": "5.00", "currency": "USD" }, ...].</summary>
    private decimal? Price(PimProduct product)
    {
        if (!product.Values.TryGetValue("price", out var values))
            return null;

        foreach (var value in values)
        {
            if (value.Data.ValueKind != JsonValueKind.Array) continue;

            foreach (var entry in value.Data.EnumerateArray())
            {
                if (entry.TryGetProperty("currency", out var cur) && cur.GetString() == currency
                    && entry.TryGetProperty("amount", out var amt)
                    && decimal.TryParse(amt.ToString(), NumberStyles.Number, CultureInfo.InvariantCulture, out var amount))
                {
                    return amount;
                }
            }
        }

        return null;
    }
}
