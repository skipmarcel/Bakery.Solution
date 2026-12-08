using System.ComponentModel.DataAnnotations;

namespace Bakery.Infrastructure.Pricing;

/// <summary>
/// The "Pricing" section of appsettings.json, bound to C# objects (the Options pattern).
/// Data annotations are validated at startup so a bad config fails fast.
/// </summary>
public class PricingOptions
{
    public const string SectionName = "Pricing";

    public List<BuyXGetYPromotion> Promotions { get; set; } = [];
}

public class BuyXGetYPromotion
{
    [Required] public string Sku { get; set; } = string.Empty;
    [Range(1, 100)] public int Buy { get; set; }
    [Range(1, 100)] public int Free { get; set; }
}
