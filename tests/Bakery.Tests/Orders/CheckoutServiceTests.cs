using Bakery.Core.Orders;
using Bakery.Core.Pricing;
using Bakery.Core.Products;

namespace Bakery.Tests.Orders;

[TestClass]
public class CheckoutServiceTests
{
    /// <summary>
    /// A stand-in for the database. CheckoutService only knows about IProductCatalog,
    /// so the test can supply this in-memory version instead.
    /// </summary>
    private sealed class FakeCatalog(params Product[] products) : IProductCatalog
    {
        public Task<IReadOnlyDictionary<string, Product>> GetBySkusAsync(IEnumerable<string> skus, CancellationToken ct = default)
        {
            var wanted = skus.ToHashSet(StringComparer.OrdinalIgnoreCase);
            IReadOnlyDictionary<string, Product> found = products.Where(p => wanted.Contains(p.Sku)).ToDictionary(p => p.Sku);
            return Task.FromResult(found);
        }
    }

    private static CheckoutService CreateService() => new(
        new FakeCatalog(
            new Product("BREAD-LOAF", "Bread Loaf", 5.00m),
            new Product("FRUIT-PASTRY", "Fruit Pastry", 2.00m)),
        new PricingEngine([new BuyXGetYFreeRule("BREAD-LOAF", 2, 1)]));

    [TestMethod]
    public async Task Quote_UsesCatalogPrices()
    {
        var quote = await CreateService().QuoteAsync([new CartLine("bread-loaf", 3)]);

        Assert.AreEqual(10.00m, quote.Total);
        Assert.AreEqual("Bread Loaf", quote.Lines[0].Item.Name);
    }

    [TestMethod]
    public async Task Quote_MergesDuplicateSkus_SoPromotionsApply()
    {
        // 2 + 1 loaves on separate lines should still earn the free third loaf.
        var quote = await CreateService().QuoteAsync([new CartLine("BREAD-LOAF", 2), new CartLine("bread-loaf", 1)]);

        Assert.AreEqual(1, quote.Lines.Count);
        Assert.AreEqual(3, quote.Lines[0].Item.Quantity);
        Assert.AreEqual(10.00m, quote.Total);
    }

    [TestMethod]
    public async Task Quote_RejectsUnknownSkus()
    {
        var ex = await Assert.ThrowsExactlyAsync<UnknownSkuException>(
            () => CreateService().QuoteAsync([new CartLine("CROISSANT", 1)]));

        StringAssert.Contains(ex.Message, "CROISSANT");
    }

    [TestMethod]
    public async Task Quote_RejectsEmptyCart()
    {
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => CreateService().QuoteAsync([]));
    }

    [TestMethod]
    public void Order_SnapshotsQuoteTotals()
    {
        var quote = new PriceQuote([new PricedLine(new LineItem("BREAD-LOAF", "Bread Loaf", 5.00m, 3), [new AppliedDiscount("promo", 5.00m)])]);

        var order = Order.FromQuote(quote, DateTimeOffset.UnixEpoch);

        Assert.AreEqual(15.00m, order.Subtotal);
        Assert.AreEqual(10.00m, order.Total);
        Assert.AreEqual(5.00m, order.Lines.Single().Discount);
    }

    private static Order TenDollarOrder() =>
        Order.FromQuote(new PriceQuote([new PricedLine(new LineItem("BREAD-LOAF", "Bread Loaf", 5.00m, 2), [])]), DateTimeOffset.UnixEpoch);

    [TestMethod]
    public void MarkPaid_RecordsPayment()
    {
        var order = TenDollarOrder();

        order.MarkPaid(amountTendered: 20.00m, changeGiven: 10.00m, DateTimeOffset.UnixEpoch);

        Assert.IsTrue(order.IsPaid);
        Assert.AreEqual(10.00m, order.ChangeGiven);
    }

    [TestMethod]
    public void MarkPaid_Twice_IsRejected()
    {
        var order = TenDollarOrder();
        order.MarkPaid(10.00m, 0m, DateTimeOffset.UnixEpoch);

        Assert.ThrowsExactly<OrderAlreadyPaidException>(() => order.MarkPaid(10.00m, 0m, DateTimeOffset.UnixEpoch));
    }

    [TestMethod]
    public void MarkPaid_Underpayment_IsRejected()
    {
        Assert.ThrowsExactly<ArgumentException>(() => TenDollarOrder().MarkPaid(5.00m, 0m, DateTimeOffset.UnixEpoch));
    }
}
