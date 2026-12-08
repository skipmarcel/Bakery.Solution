namespace Bakery.Core.Pricing;

/// <summary>
/// Applies every registered pricing rule to every line. Adding a new promotion
/// type means writing a new IPricingRule; this class never has to change.
/// </summary>
public class PricingEngine(IEnumerable<IPricingRule> rules)
{
    private readonly IReadOnlyList<IPricingRule> _rules = rules.ToList();

    public PriceQuote Quote(IEnumerable<LineItem> items)
    {
        var lines = items.Select(PriceLine).ToList();
        return new PriceQuote(lines);
    }

    private PricedLine PriceLine(LineItem item)
    {
        Guard.Positive(item.Quantity, nameof(item.Quantity));
        Guard.NotNegative(item.UnitPrice, nameof(item.UnitPrice));

        var discounts = new List<AppliedDiscount>();
        decimal remaining = item.Subtotal;

        foreach (var rule in _rules)
        {
            var discount = rule.Evaluate(item);
            if (discount is null || discount.Amount <= 0)
                continue;

            // Defensive: stacked promotions can never push a line below zero.
            var capped = Math.Min(discount.Amount, remaining);
            if (capped <= 0)
                break;

            discounts.Add(discount with { Amount = capped });
            remaining -= capped;
        }

        return new PricedLine(item, discounts);
    }
}
