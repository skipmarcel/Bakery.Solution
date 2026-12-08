using System.ComponentModel.DataAnnotations;

namespace Bakery.Infrastructure.Pim;

/// <summary>The "Pim" configuration section: how to reach the PIM and how to read its data.</summary>
public class PimOptions
{
    public const string SectionName = "Pim";

    [Required, Url] public string BaseUrl { get; set; } = string.Empty;
    [Required] public string ClientId { get; set; } = string.Empty;
    [Required] public string ClientSecret { get; set; } = string.Empty;

    /// <summary>Which translation to import, e.g. en_US.</summary>
    [Required] public string Locale { get; set; } = "en_US";

    /// <summary>Which price to import when a product has prices in several currencies.</summary>
    [Required, StringLength(3, MinimumLength = 3)] public string Currency { get; set; } = "USD";

    [Range(1, 100)] public int PageSize { get; set; } = 25;

    /// <summary>How often the background sync runs. 0 turns it off (sync on demand only).</summary>
    [Range(0, 24 * 60)] public int SyncIntervalMinutes { get; set; }
}

/// <summary>The "Dam" configuration section.</summary>
public class DamOptions
{
    public const string SectionName = "Dam";

    [Required, Url] public string BaseUrl { get; set; } = string.Empty;
    [Required] public string ApiKey { get; set; } = string.Empty;
}
