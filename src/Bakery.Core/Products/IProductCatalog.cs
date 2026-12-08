namespace Bakery.Core.Products;

/// <summary>
/// What the domain needs from product storage. Core defines the interface;
/// Bakery.Infrastructure implements it with EF Core (dependency inversion).
/// </summary>
public interface IProductCatalog
{
    /// <summary>Returns the products found for the given SKUs, keyed by upper-case SKU.</summary>
    Task<IReadOnlyDictionary<string, Product>> GetBySkusAsync(IEnumerable<string> skus, CancellationToken ct = default);
}
