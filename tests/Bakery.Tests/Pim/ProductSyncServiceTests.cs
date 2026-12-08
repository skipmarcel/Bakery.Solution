using Bakery.Core.Products;
using Bakery.Infrastructure.Data;
using Bakery.Infrastructure.Pim;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Bakery.Tests.Pim;

/// <summary>
/// Runs the real sync against a real (in-memory) SQLite database, with fake PIM and DAM clients.
/// </summary>
[TestClass]
public sealed class ProductSyncServiceTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly FakePimClient _pim = new();
    private readonly FakeDamClient _dam = new();

    public ProductSyncServiceTests()
    {
        // An in-memory SQLite database lives as long as its connection stays open.
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        using var db = NewDb();
        db.Database.Migrate(); // same migrations as production, including the seeded BREAD-LOAF and FRUIT-PASTRY
    }

    public void Dispose() => _connection.Dispose();

    private BakeryDbContext NewDb() =>
        new(new DbContextOptionsBuilder<BakeryDbContext>()
            .UseSqlite(_connection, sql => sql.MigrationsAssembly("Bakery.Migrations.Sqlite"))
            .Options);

    private async Task<SyncRun> SyncAsync(bool full = true, SyncGate? gate = null)
    {
        using var db = NewDb();
        var service = new ProductSyncService(db, _pim, _dam,
            Options.Create(new PimOptions { Locale = "en_US", Currency = "USD" }),
            gate ?? new SyncGate(), TimeProvider.System, NullLogger<ProductSyncService>.Instance);
        return await service.SyncAsync(full);
    }

    private Product? Find(string sku)
    {
        using var db = NewDb();
        return db.Products.AsNoTracking().SingleOrDefault(p => p.Sku == sku);
    }

    [TestMethod]
    public async Task NewProduct_IsCreated_WithDamImage()
    {
        _dam.Known.Add("croissant");
        _pim.Products.Add(PimTestData.Product("CROISSANT", name: "Butter Croissant", price: "3.25", image: "croissant"));

        var run = await SyncAsync();

        Assert.AreEqual(SyncStatus.Succeeded, run.Status);
        Assert.AreEqual(1, run.Created);
        var product = Find("CROISSANT")!;
        Assert.AreEqual(3.25m, product.UnitPrice);
        Assert.AreEqual("https://images.test/croissant.jpg", product.ImageUrl);
    }

    [TestMethod]
    public async Task ExistingProduct_IsUpdated_ThenUnchangedOnRerun()
    {
        _pim.Products.Add(PimTestData.Product("BREAD-LOAF", name: "Country White Loaf", price: "5.50"));

        var first = await SyncAsync();
        var second = await SyncAsync();

        Assert.AreEqual(1, first.Updated);
        Assert.AreEqual(1, second.Unchanged); // idempotent: re-running changes nothing
        Assert.AreEqual("Country White Loaf", Find("BREAD-LOAF")!.Name);
        Assert.AreEqual(5.50m, Find("BREAD-LOAF")!.UnitPrice);
    }

    [TestMethod]
    public async Task DisabledProduct_IsDeactivated_NotDeleted()
    {
        _pim.Products.Add(PimTestData.Product("FRUIT-PASTRY", enabled: false));

        var run = await SyncAsync();

        Assert.AreEqual(1, run.Deactivated);
        Assert.IsFalse(Find("FRUIT-PASTRY")!.IsActive);
    }

    [TestMethod]
    public async Task NewProductWithoutPrice_IsReported_AndNotImported()
    {
        _pim.Products.Add(PimTestData.Product("SEASONAL-PIE", price: null));
        _pim.Products.Add(PimTestData.Product("COOKIE", price: "1.80", currency: "EUR"));
        _pim.Products.Add(PimTestData.Product("BAGUETTE", price: "4.00"));

        var run = await SyncAsync();

        Assert.AreEqual(2, run.Failed);
        Assert.AreEqual(1, run.Created); // the good product still gets in
        Assert.IsNull(Find("SEASONAL-PIE"));
        Assert.IsTrue(run.Issues.Any(i => i.StartsWith("SEASONAL-PIE: no USD price")));
    }

    [TestMethod]
    public async Task ExistingProductWithoutPrice_KeepsItsCurrentPrice()
    {
        _pim.Products.Add(PimTestData.Product("BREAD-LOAF", name: "Country White Loaf", price: null));

        var run = await SyncAsync();

        Assert.AreEqual(1, run.Updated);
        Assert.AreEqual(5.00m, Find("BREAD-LOAF")!.UnitPrice);
    }

    [TestMethod]
    public async Task MissingImage_IsAWarning_ProductStillImported()
    {
        _pim.Products.Add(PimTestData.Product("BAGUETTE", image: "nope"));

        var run = await SyncAsync();

        Assert.AreEqual(1, run.Created);
        Assert.IsNull(Find("BAGUETTE")!.ImageUrl);
        Assert.IsTrue(run.Issues.Any(i => i.Contains("not found in DAM")));
    }

    [TestMethod]
    public async Task IncrementalSync_AsksOnlyForChangesSinceLastSuccess()
    {
        var first = await SyncAsync(full: true);
        await SyncAsync(full: false);

        Assert.IsNotNull(_pim.LastUpdatedSince);
        Assert.IsTrue(_pim.LastUpdatedSince < first.StartedAt, "should overlap the previous run slightly");
        Assert.IsTrue(_pim.LastUpdatedSince > first.StartedAt.AddMinutes(-10));
    }

    [TestMethod]
    public async Task PimOutage_MarksRunFailed()
    {
        _pim.Products.Add(PimTestData.Product("BAGUETTE"));
        _pim.Products.Add(PimTestData.Product("CROISSANT"));
        _pim.FailAfterFirst = true;

        var run = await SyncAsync();

        Assert.AreEqual(SyncStatus.Failed, run.Status);
        StringAssert.Contains(run.Error, "connection lost");
        using var db = NewDb();
        Assert.AreEqual(SyncStatus.Failed, db.SyncRuns.Single().Status); // the failure is recorded
    }

    [TestMethod]
    public async Task ConcurrentSync_IsRejected()
    {
        var gate = new SyncGate();
        Assert.IsTrue(gate.TryEnter()); // simulate a sync already in progress

        await Assert.ThrowsExactlyAsync<SyncAlreadyRunningException>(() => SyncAsync(gate: gate));
    }

    [TestMethod]
    public async Task DamIsCalledOncePerImage()
    {
        _dam.Known.Add("shared");
        _pim.Products.Add(PimTestData.Product("A1", image: "shared"));
        _pim.Products.Add(PimTestData.Product("A2", image: "shared"));

        await SyncAsync();

        Assert.AreEqual(1, _dam.Calls);
    }
}
