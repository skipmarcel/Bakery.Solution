namespace Bakery.Core.Pricing;

/// <summary>
/// A pricing strategy. Each promotion type implements this interface, so the
/// PricingEngine can apply any rule without knowing how it works inside.
/// </summary>
public interface IPricingRule
{
    /// <summary>Returns the discount for this line, or null if the rule doesn't apply.</summary>
    AppliedDiscount? Evaluate(LineItem line);
}
