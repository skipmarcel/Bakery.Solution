using Bakery.Core.Pricing;
using Bakery.Core.Products;

namespace Bakery.Core.Orders;

/// <summary>A requested product and quantity, before we know its price.</summary>
public record CartLine(string Sku, int Quantity);

/// <summary>Thrown when a cart references SKUs the catalog doesn't have or no longer sells.</summary>
public class UnknownSkuException(IEnumerable<string> skus)
    : ArgumentException($"Unknown or unavailable product SKU(s): {string.Join(", ", skus)}.");

/// <summary>
/// Turns a customer's cart into a priced quote: validates it, looks up current
/// prices, and runs the pricing engine.
/// </summary>
public class CheckoutService(IProductCatalog catalog, PricingEngine pricingEngine)
{
    public async Task<PriceQuote> QuoteAsync(IReadOnlyCollection<CartLine> cart, CancellationToken ct = default)
    {
        if (cart is null || cart.Count == 0)
            throw new ArgumentException("The cart is empty.", nameof(cart));

        // Merge duplicate SKUs ("2 bread" + "1 bread" = "3 bread") so promotions see the full quantity.
        var merged = cart
            .Select(l => new CartLine(Guard.NotBlank(l.Sku, nameof(l.Sku)).ToUpperInvariant(), Guard.Positive(l.Quantity, nameof(l.Quantity))))
            .GroupBy(l => l.Sku)
            .Select(g => new CartLine(g.Key, g.Sum(l => l.Quantity)))
            .ToList();

        var products = await catalog.GetBySkusAsync(merged.Select(l => l.Sku), ct);

        // Inactive products are treated like unknown ones: they can't be bought.
        var missing = merged
            .Where(l => !products.TryGetValue(l.Sku, out var p) || !p.IsActive)
            .Select(l => l.Sku)
            .ToList();
        if (missing.Count > 0)
            throw new UnknownSkuException(missing);

        var items = merged.Select(l =>
        {
            var product = products[l.Sku];
            return new LineItem(product.Sku, product.Name, product.UnitPrice, l.Quantity);
        });

        return pricingEngine.Quote(items);
    }
}
