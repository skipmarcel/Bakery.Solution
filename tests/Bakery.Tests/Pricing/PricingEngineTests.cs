using Bakery.Core.Pricing;

namespace Bakery.Tests.Pricing;

/// <summary>
/// The bread and pastry cases are the original 2023 BreadTests scenarios,
/// now run through the PricingEngine to prove the refactor kept the same prices.
/// </summary>
[TestClass]
public class PricingEngineTests
{
    private const decimal BreadPrice = 5.00m;
    private const decimal PastryPrice = 2.00m;

    // The same promotions the bakery runs: Buy 2 bread get 1 free, Buy 3 pastries get 1 free.
    private static readonly PricingEngine Engine = new(
    [
        new BuyXGetYFreeRule("BREAD-LOAF", buy: 2, free: 1),
        new BuyXGetYFreeRule("FRUIT-PASTRY", buy: 3, free: 1),
    ]);

    private static LineItem Bread(int qty) => new("BREAD-LOAF", "Bread Loaf", BreadPrice, qty);
    private static LineItem Pastry(int qty) => new("FRUIT-PASTRY", "Fruit Pastry", PastryPrice, qty);

    [TestMethod]
    [DataRow(1, 5.00)]   // one loaf: full price
    [DataRow(2, 10.00)]  // two loaves: no free loaf yet
    [DataRow(3, 10.00)]  // third loaf is free
    [DataRow(7, 25.00)]  // two free loaves: pay for 5
    public void Bread_IsBuyTwoGetOneFree(int quantity, double expectedTotal)
    {
        var quote = Engine.Quote([Bread(quantity)]);

        Assert.AreEqual((decimal)expectedTotal, quote.Total);
    }

    [TestMethod]
    [DataRow(4, 6.00)]   // fourth pastry is free
    [DataRow(7, 12.00)]  // one free pastry: pay for 6
    [DataRow(8, 12.00)]  // two free pastries: pay for 6
    public void Pastry_IsBuyThreeGetOneFree(int quantity, double expectedTotal)
    {
        var quote = Engine.Quote([Pastry(quantity)]);

        Assert.AreEqual((decimal)expectedTotal, quote.Total);
    }

    [TestMethod]
    public void Quote_CombinesLines_AndReportsDiscounts()
    {
        var quote = Engine.Quote([Bread(3), Pastry(4)]);

        Assert.AreEqual(23.00m, quote.Subtotal);      // 3 x $5 + 4 x $2
        Assert.AreEqual(7.00m, quote.DiscountTotal);  // one free loaf + one free pastry
        Assert.AreEqual(16.00m, quote.Total);
        Assert.AreEqual("Buy 2 get 1 free", quote.Lines[0].Discounts.Single().Description);
    }

    [TestMethod]
    public void Product_WithNoPromotion_PaysFullPrice()
    {
        var quote = Engine.Quote([new LineItem("SOURDOUGH", "Sourdough", 8.00m, 5)]);

        Assert.AreEqual(40.00m, quote.Total);
        Assert.AreEqual(0, quote.Lines[0].Discounts.Count);
    }

    [TestMethod]
    public void StackedRules_NeverDiscountBelowZero()
    {
        // Two overlapping "buy 1 get 1" rules would each give half off; the cap stops the second going negative.
        var greedy = new PricingEngine(
        [
            new BuyXGetYFreeRule("BREAD-LOAF", 1, 1),
            new BuyXGetYFreeRule("BREAD-LOAF", 1, 1),
            new BuyXGetYFreeRule("BREAD-LOAF", 1, 1),
        ]);

        var quote = greedy.Quote([Bread(2)]);

        Assert.AreEqual(0.00m, quote.Total);
        Assert.AreEqual(10.00m, quote.DiscountTotal);
    }

    [TestMethod]
    public void ZeroQuantity_IsRejected()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Engine.Quote([Bread(0)]));
    }

    [TestMethod]
    public void Rule_WithInvalidSettings_IsRejected()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new BuyXGetYFreeRule("BREAD-LOAF", 0, 1));
    }
}
