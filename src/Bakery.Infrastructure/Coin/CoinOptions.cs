using System.ComponentModel.DataAnnotations;

namespace Bakery.Infrastructure.Coin;

/// <summary>The "Services:Coin" configuration section.</summary>
public class CoinOptions
{
    public const string SectionName = "Services:Coin";

    [Required, Url]
    public string BaseUrl { get; set; } = string.Empty;
}
