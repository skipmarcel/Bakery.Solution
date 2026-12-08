namespace Bakery.Core.Pricing;

/// <summary>
/// "Buy X, get Y free" for one SKU. Bread is Buy 2 Get 1; pastries are Buy 3 Get 1.
/// This replaces the separate BreadDeal and PastryDeal classes from the 2023 console app.
/// </summary>
public class BuyXGetYFreeRule : IPricingRule
{
    private readonly string _sku;
    private readonly int _buy;
    private readonly int _free;

    public BuyXGetYFreeRule(string sku, int buy, int free)
    {
        _sku = Guard.NotBlank(sku, nameof(sku)).ToUpperInvariant();
        _buy = Guard.Positive(buy, nameof(buy));
        _free = Guard.Positive(free, nameof(free));
    }

    public AppliedDiscount? Evaluate(LineItem line)
    {
        if (!string.Equals(line.Sku, _sku, StringComparison.OrdinalIgnoreCase))
            return null;

        // Every complete group of (buy + free) items earns `free` items at no charge.
        // e.g. Buy 2 Get 1, 7 loaves: 7 / 3 = 2 full groups -> 2 free loaves.
        int completeGroups = line.Quantity / (_buy + _free);
        int freeItems = completeGroups * _free;
        if (freeItems == 0)
            return null;

        return new AppliedDiscount($"Buy {_buy} get {_free} free", freeItems * line.UnitPrice);
    }
}
