using Bakery.Core.Pricing;

namespace Bakery.Core.Orders;

/// <summary>
/// A placed order. Totals and line prices are snapshots taken at checkout, so
/// later price changes never alter a past order.
/// </summary>
public class Order
{
    private readonly List<OrderLine> _lines = [];

    public int Id { get; private set; }
    public DateTimeOffset PlacedAt { get; private set; }
    public decimal Subtotal { get; private set; }
    public decimal DiscountTotal { get; private set; }
    public decimal Total { get; private set; }

    public DateTimeOffset? PaidAt { get; private set; }
    public decimal? AmountTendered { get; private set; }
    public decimal? ChangeGiven { get; private set; }
    public bool IsPaid => PaidAt is not null;

    /// <summary>Read-only view: lines can only be added through the factory below.</summary>
    public IReadOnlyList<OrderLine> Lines => _lines;

    private Order() { } // for EF Core

    public static Order FromQuote(PriceQuote quote, DateTimeOffset placedAt)
    {
        ArgumentNullException.ThrowIfNull(quote);
        if (quote.Lines.Count == 0)
            throw new ArgumentException("An order needs at least one line.", nameof(quote));

        var order = new Order
        {
            PlacedAt = placedAt,
            Subtotal = quote.Subtotal,
            DiscountTotal = quote.DiscountTotal,
            Total = quote.Total,
        };

        foreach (var line in quote.Lines)
        {
            order._lines.Add(new OrderLine(
                line.Item.Sku,
                line.Item.Name,
                line.Item.UnitPrice,
                line.Item.Quantity,
                line.DiscountTotal,
                line.Total));
        }

        return order;
    }

    /// <summary>Records a cash payment. An order can only be paid once, and in full.</summary>
    public void MarkPaid(decimal amountTendered, decimal changeGiven, DateTimeOffset paidAt)
    {
        if (IsPaid)
            throw new OrderAlreadyPaidException(Id);
        if (amountTendered < Total)
            throw new ArgumentException($"Amount tendered (${amountTendered:0.00}) is less than the order total (${Total:0.00}).", nameof(amountTendered));
        if (amountTendered - changeGiven != Total)
            throw new ArgumentException("Change does not match the amount tendered minus the order total.", nameof(changeGiven));

        AmountTendered = amountTendered;
        ChangeGiven = changeGiven;
        PaidAt = paidAt;
    }
}

public class OrderAlreadyPaidException(int orderId) : InvalidOperationException($"Order {orderId} has already been paid.");

public class OrderLine
{
    public int Id { get; private set; }
    public int OrderId { get; private set; }
    public string Sku { get; private set; } = string.Empty;
    public string ProductName { get; private set; } = string.Empty;
    public decimal UnitPrice { get; private set; }
    public int Quantity { get; private set; }
    public decimal Discount { get; private set; }
    public decimal LineTotal { get; private set; }

    private OrderLine() { } // for EF Core

    internal OrderLine(string sku, string productName, decimal unitPrice, int quantity, decimal discount, decimal lineTotal)
    {
        Sku = sku;
        ProductName = productName;
        UnitPrice = unitPrice;
        Quantity = quantity;
        Discount = discount;
        LineTotal = lineTotal;
    }
}
