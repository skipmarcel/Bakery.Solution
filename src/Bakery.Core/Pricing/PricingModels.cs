namespace Bakery.Core.Pricing;

/// <summary>One product and quantity to be priced.</summary>
public record LineItem(string Sku, string Name, decimal UnitPrice, int Quantity)
{
    public decimal Subtotal => UnitPrice * Quantity;
}

/// <summary>A discount a pricing rule granted, with a human-readable reason.</summary>
public record AppliedDiscount(string Description, decimal Amount);

/// <summary>A line after pricing: the item, the discounts applied, and what the customer pays.</summary>
public record PricedLine(LineItem Item, IReadOnlyList<AppliedDiscount> Discounts)
{
    public decimal DiscountTotal => Discounts.Sum(d => d.Amount);
    public decimal Total => Item.Subtotal - DiscountTotal;
}

/// <summary>The full priced order.</summary>
public record PriceQuote(IReadOnlyList<PricedLine> Lines)
{
    public decimal Subtotal => Lines.Sum(l => l.Item.Subtotal);
    public decimal DiscountTotal => Lines.Sum(l => l.DiscountTotal);
    public decimal Total => Lines.Sum(l => l.Total);
}
