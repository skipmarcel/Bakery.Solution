using Bakery.Api.Contracts;
using Bakery.Api.Security;
using Microsoft.AspNetCore.Authorization;
using Bakery.Core.Products;
using Bakery.Infrastructure.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Bakery.Api.Controllers;

/// <summary>
/// REST endpoints for the product catalog. Products are addressed by SKU, the
/// identifier other systems (like a PIM) share, rather than by database Id.
/// Reading is public; creating, changing and deleting need the admin API key.
/// </summary>
[ApiController]
[Route("api/products")]
public class ProductsController(BakeryDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<IEnumerable<ProductResponse>> GetAll(CancellationToken ct) =>
        await db.Products
            .AsNoTracking() // read-only query: skip change tracking for speed
            .OrderBy(p => p.Name)
            .Select(p => ProductResponse.From(p))
            .ToListAsync(ct);

    [HttpGet("{sku}")]
    public async Task<ActionResult<ProductResponse>> GetBySku(string sku, CancellationToken ct)
    {
        var product = await FindAsync(sku, ct);
        return product is null ? NotFound() : ProductResponse.From(product);
    }

    [HttpPost]
    [Authorize(Policy = ApiKeyAuthenticationHandler.AdminPolicy)]
    public async Task<ActionResult<ProductResponse>> Create(UpsertProductRequest request, CancellationToken ct)
    {
        if (await FindAsync(request.Sku, ct) is not null)
            return Conflict(new ProblemDetails { Title = $"A product with SKU '{request.Sku}' already exists." });

        var product = new Product(request.Sku, request.Name, request.UnitPrice, request.Description, request.ImageUrl);
        db.Products.Add(product);
        await db.SaveChangesAsync(ct);

        // 201 Created, with a Location header pointing at the new resource.
        return CreatedAtAction(nameof(GetBySku), new { sku = product.Sku }, ProductResponse.From(product));
    }

    [HttpPut("{sku}")]
    [Authorize(Policy = ApiKeyAuthenticationHandler.AdminPolicy)]
    public async Task<ActionResult<ProductResponse>> Update(string sku, UpsertProductRequest request, CancellationToken ct)
    {
        var product = await FindAsync(sku, ct);
        if (product is null) return NotFound();

        product.Update(request.Name, request.UnitPrice, request.Description, request.ImageUrl);
        await db.SaveChangesAsync(ct);
        return ProductResponse.From(product);
    }

    [HttpDelete("{sku}")]
    [Authorize(Policy = ApiKeyAuthenticationHandler.AdminPolicy)]
    public async Task<IActionResult> Delete(string sku, CancellationToken ct)
    {
        var product = await FindAsync(sku, ct);
        if (product is null) return NotFound();

        db.Products.Remove(product);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    private Task<Product?> FindAsync(string sku, CancellationToken ct)
    {
        var normalized = sku.Trim().ToUpperInvariant(); // SKUs are stored upper-case
        return db.Products.FirstOrDefaultAsync(p => p.Sku == normalized, ct);
    }
}
