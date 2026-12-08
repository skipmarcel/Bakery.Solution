using Bakery.Infrastructure.Pim;

namespace Bakery.Tests.Pim;

[TestClass]
public class PimProductMapperTests
{
    private readonly PimProductMapper _mapper = new(locale: "en_US", currency: "USD");

    [TestMethod]
    public void Maps_AkeneoValues_ForConfiguredLocaleAndCurrency()
    {
        var mapped = _mapper.Map(PimTestData.Product("baguette", name: "French Baguette", nameEs: "Baguette Francesa",
            price: "4.00", image: "baguette", description: "Crisp crust."));

        Assert.AreEqual("BAGUETTE", mapped.Sku);           // SKUs normalized to upper case
        Assert.AreEqual("French Baguette", mapped.Name);   // en_US, not es_MX
        Assert.AreEqual(4.00m, mapped.Price);
        Assert.AreEqual("baguette", mapped.ImageCode);
        Assert.AreEqual("Crisp crust.", mapped.Description);
    }

    [TestMethod]
    public void OtherLocale_CanBeSelected()
    {
        var spanish = new PimProductMapper("es_MX", "USD");

        var mapped = spanish.Map(PimTestData.Product("BAGUETTE", name: "French Baguette", nameEs: "Baguette Francesa"));

        Assert.AreEqual("Baguette Francesa", mapped.Name);
    }

    [TestMethod]
    public void PriceInAnotherCurrency_IsNull()
    {
        var mapped = _mapper.Map(PimTestData.Product("COOKIE", price: "1.80", currency: "EUR"));

        Assert.IsNull(mapped.Price);
    }

    [TestMethod]
    public void MalformedPrice_IsNull_NotAnException()
    {
        var mapped = _mapper.Map(PimTestData.Product("COOKIE", price: "one dollar"));

        Assert.IsNull(mapped.Price);
    }

    [TestMethod]
    public void MissingAttributes_AreNull()
    {
        var mapped = _mapper.Map(PimTestData.Product("BARE", name: null, price: null));

        Assert.IsNull(mapped.Name);
        Assert.IsNull(mapped.Price);
        Assert.IsNull(mapped.ImageCode);
    }
}
