using System.ComponentModel.DataAnnotations;
using Bakery.Core.Products;

namespace Bakery.Api.Contracts;

/// <summary>What the API returns for a product.</summary>
public record ProductResponse(int Id, string Sku, string Name, string? Description, decimal UnitPrice, string? ImageUrl, bool IsActive)
{
    public static ProductResponse From(Product p) => new(p.Id, p.Sku, p.Name, p.Description, p.UnitPrice, p.ImageUrl, p.IsActive);
}

/// <summary>
/// What a client sends to create or update a product. The attributes are checked
/// automatically by [ApiController]; invalid requests get a 400 before our code runs.
/// </summary>
public record UpsertProductRequest(
    [Required, StringLength(64)] string Sku,
    [Required, StringLength(200)] string Name,
    [Range(0, 100_000)] decimal UnitPrice,
    [StringLength(2000)] string? Description,
    [StringLength(1000), Url] string? ImageUrl);
