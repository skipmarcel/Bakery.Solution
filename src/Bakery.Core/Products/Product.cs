namespace Bakery.Core.Products;

/// <summary>
/// A product the bakery sells. Properties have private setters so the only way
/// to change a product is through methods that validate the new values.
/// </summary>
public class Product
{
    public int Id { get; private set; }

    /// <summary>Stock-keeping unit: the business identifier shared with other systems (e.g. the PIM).</summary>
    public string Sku { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;
    public string? Description { get; private set; }
    public decimal UnitPrice { get; private set; }
    public string? ImageUrl { get; private set; }

    // Parameterless constructor for Entity Framework, which needs to create
    // objects when it reads rows from the database.
    private Product() { }

    public Product(string sku, string name, decimal unitPrice, string? description = null, string? imageUrl = null)
    {
        Sku = Guard.NotBlank(sku, nameof(sku)).ToUpperInvariant();
        Update(name, unitPrice, description, imageUrl);
    }

    public void Update(string name, decimal unitPrice, string? description, string? imageUrl)
    {
        Name = Guard.NotBlank(name, nameof(name));
        UnitPrice = Guard.NotNegative(unitPrice, nameof(unitPrice));
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        ImageUrl = string.IsNullOrWhiteSpace(imageUrl) ? null : imageUrl.Trim();
    }
}
