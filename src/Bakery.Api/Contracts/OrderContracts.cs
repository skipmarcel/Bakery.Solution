using System.ComponentModel.DataAnnotations;
using Bakery.Core.Orders;
using Bakery.Core.Pricing;

namespace Bakery.Api.Contracts;

public record CartLineRequest(
    [Required, StringLength(64)] string Sku,
    [Range(1, 1000)] int Quantity);

public record CartRequest(
    [Required, MinLength(1), MaxLength(100)] List<CartLineRequest> Lines)
{
    public List<CartLine> ToCart() => Lines.Select(l => new CartLine(l.Sku, l.Quantity)).ToList();
}

public record DiscountResponse(string Description, decimal Amount);

public record QuoteLineResponse(string Sku, string Name, decimal UnitPrice, int Quantity, decimal Subtotal, IReadOnlyList<DiscountResponse> Discounts, decimal Total);

public record QuoteResponse(IReadOnlyList<QuoteLineResponse> Lines, decimal Subtotal, decimal DiscountTotal, decimal Total)
{
    public static QuoteResponse From(PriceQuote q) => new(
        q.Lines.Select(l => new QuoteLineResponse(
            l.Item.Sku, l.Item.Name, l.Item.UnitPrice, l.Item.Quantity, l.Item.Subtotal,
            l.Discounts.Select(d => new DiscountResponse(d.Description, d.Amount)).ToList(),
            l.Total)).ToList(),
        q.Subtotal, q.DiscountTotal, q.Total);
}

public record PaymentRequest([Range(0.01, 1_000_000)] decimal AmountTendered);

public record ChangeItemResponse(string Denomination, int Count);

public record PaymentResponse(int OrderId, decimal Total, decimal AmountTendered, decimal Change, IReadOnlyList<ChangeItemResponse> ChangeBreakdown);

public record OrderLineResponse(string Sku, string ProductName, decimal UnitPrice, int Quantity, decimal Discount, decimal LineTotal);

public record OrderResponse(
    int Id, DateTimeOffset PlacedAt, IReadOnlyList<OrderLineResponse> Lines,
    decimal Subtotal, decimal DiscountTotal, decimal Total,
    bool IsPaid, DateTimeOffset? PaidAt, decimal? AmountTendered, decimal? ChangeGiven)
{
    public static OrderResponse From(Order o) => new(
        o.Id, o.PlacedAt,
        o.Lines.Select(l => new OrderLineResponse(l.Sku, l.ProductName, l.UnitPrice, l.Quantity, l.Discount, l.LineTotal)).ToList(),
        o.Subtotal, o.DiscountTotal, o.Total,
        o.IsPaid, o.PaidAt, o.AmountTendered, o.ChangeGiven);
}
