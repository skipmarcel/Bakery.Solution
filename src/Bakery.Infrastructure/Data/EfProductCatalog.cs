using Bakery.Core.Products;
using Microsoft.EntityFrameworkCore;

namespace Bakery.Infrastructure.Data;

/// <summary>EF Core implementation of the domain's IProductCatalog.</summary>
public class EfProductCatalog(BakeryDbContext db) : IProductCatalog
{
    public async Task<IReadOnlyDictionary<string, Product>> GetBySkusAsync(IEnumerable<string> skus, CancellationToken ct = default)
    {
        var wanted = skus.Select(s => s.ToUpperInvariant()).Distinct().ToList();

        // One query for all SKUs (SQL "WHERE Sku IN (...)") instead of one query per line.
        return await db.Products
            .AsNoTracking()
            .Where(p => wanted.Contains(p.Sku))
            .ToDictionaryAsync(p => p.Sku, ct);
    }
}
