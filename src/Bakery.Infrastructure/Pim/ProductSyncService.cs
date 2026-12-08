using Bakery.Core;
using Bakery.Core.Products;
using Bakery.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bakery.Infrastructure.Pim;

/// <summary>Thrown when a sync is requested while another one is still running.</summary>
public class SyncAlreadyRunningException() : InvalidOperationException("A PIM sync is already running.");

/// <summary>Ensures only one sync runs at a time across the whole app (registered as a singleton).</summary>
public sealed class SyncGate
{
    private readonly SemaphoreSlim _semaphore = new(1, 1);
    public bool TryEnter() => _semaphore.Wait(0);
    public void Exit() => _semaphore.Release();
}

/// <summary>
/// Imports products from the PIM into the Bakery catalog.
/// Upserts by SKU, so it is safe to re-run (idempotent). One bad product is
/// recorded as an issue and skipped; it never stops the rest of the sync.
/// </summary>
public class ProductSyncService(
    BakeryDbContext db,
    IPimClient pim,
    IDamClient dam,
    IOptions<PimOptions> options,
    SyncGate gate,
    TimeProvider clock,
    ILogger<ProductSyncService> logger)
{
    private const int BatchSize = 50;

    /// <summary>Overlap with the previous run, in case the PIM's clock and ours disagree slightly.</summary>
    private static readonly TimeSpan IncrementalOverlap = TimeSpan.FromMinutes(5);

    public async Task<SyncRun> SyncAsync(bool fullSync, CancellationToken ct = default)
    {
        if (!gate.TryEnter())
            throw new SyncAlreadyRunningException();

        try
        {
            return await RunAsync(fullSync, ct);
        }
        finally
        {
            gate.Exit();
        }
    }

    private async Task<SyncRun> RunAsync(bool fullSync, CancellationToken ct)
    {
        DateTimeOffset? since = null;
        if (!fullSync)
        {
            // Load the successful runs and pick the latest in memory: SQLite can't ORDER BY a DateTimeOffset column.
            var lastSuccess = (await db.SyncRuns.AsNoTracking()
                    .Where(r => r.Status == SyncStatus.Succeeded)
                    .Select(r => r.StartedAt)
                    .ToListAsync(ct))
                .DefaultIfEmpty()
                .Max();
            since = lastSuccess == default ? null : lastSuccess - IncrementalOverlap;
        }

        var run = new SyncRun(clock.GetUtcNow(), since);
        db.SyncRuns.Add(run);
        await db.SaveChangesAsync(ct);
        logger.LogInformation("PIM sync {RunId} started ({Mode})", run.Id, run.IsFullSync ? "full" : $"changes since {since:u}");

        var mapper = new PimProductMapper(options.Value.Locale, options.Value.Currency);
        var imageCache = new Dictionary<string, string?>(); // each image code is looked up in the DAM once per run

        try
        {
            var batch = new List<MappedProduct>(BatchSize);
            await foreach (var pimProduct in pim.GetProductsAsync(since, ct))
            {
                batch.Add(mapper.Map(pimProduct));
                if (batch.Count == BatchSize)
                {
                    await ProcessBatchAsync(batch, run, imageCache, ct);
                    batch.Clear();
                }
            }
            if (batch.Count > 0)
                await ProcessBatchAsync(batch, run, imageCache, ct);

            run.Succeed(clock.GetUtcNow());
        }
        catch (ExternalServiceException ex)
        {
            // Batches already saved stay saved. The next incremental sync starts from the
            // last *successful* run, so anything missed here is picked up then.
            logger.LogError(ex, "PIM sync {RunId} failed", run.Id);
            db.ChangeTracker.Clear(); // drop half-processed changes from the failed batch
            db.SyncRuns.Attach(run);
            run.Fail(clock.GetUtcNow(), ex.Message);
        }

        await db.SaveChangesAsync(ct); // run is tracked: EF writes only what changed

        logger.LogInformation(
            "PIM sync {RunId} {Status}: {Created} created, {Updated} updated, {Unchanged} unchanged, {Deactivated} deactivated, {Skipped} skipped, {Failed} failed",
            run.Id, run.Status, run.Created, run.Updated, run.Unchanged, run.Deactivated, run.Skipped, run.Failed);
        return run;
    }

    private async Task ProcessBatchAsync(List<MappedProduct> batch, SyncRun run, Dictionary<string, string?> imageCache, CancellationToken ct)
    {
        // One query for the whole batch instead of one per product.
        var skus = batch.Select(p => p.Sku).ToList();
        var existing = await db.Products.Where(p => skus.Contains(p.Sku)).ToDictionaryAsync(p => p.Sku, ct);

        foreach (var incoming in batch)
        {
            existing.TryGetValue(incoming.Sku, out var product);
            try
            {
                await ApplyAsync(incoming, product, run, imageCache, ct);
            }
            catch (ArgumentException ex) // a Guard clause rejected the data
            {
                run.Failed++;
                run.AddIssue(incoming.Sku, ex.Message);
            }
        }

        await db.SaveChangesAsync(ct);
    }

    private async Task ApplyAsync(MappedProduct incoming, Product? product, SyncRun run, Dictionary<string, string?> imageCache, CancellationToken ct)
    {
        // Disabled in the PIM: stop selling it, but keep the row for order history.
        if (!incoming.Enabled)
        {
            if (product is { IsActive: true })
            {
                product.Deactivate();
                run.Deactivated++;
            }
            else
            {
                run.Skipped++;
            }
            return;
        }

        if (string.IsNullOrWhiteSpace(incoming.Name))
        {
            run.Failed++;
            run.AddIssue(incoming.Sku, $"no name for locale {options.Value.Locale}.");
            return;
        }

        // PIMs often don't own prices (an ERP does). A new product can't be sold without one;
        // an existing product keeps its current price.
        decimal? price = incoming.Price ?? product?.UnitPrice;
        if (price is null)
        {
            run.Failed++;
            run.AddIssue(incoming.Sku, $"no {options.Value.Currency} price; not imported.");
            return;
        }

        string? imageUrl = product?.ImageUrl;
        if (incoming.ImageCode is { } code)
        {
            if (!imageCache.TryGetValue(code, out var url))
                imageCache[code] = url = await dam.GetAssetUrlAsync(code, ct);

            if (url is null)
                run.AddIssue(incoming.Sku, $"image '{code}' not found in DAM; imported without image.");
            else
                imageUrl = url;
        }

        if (product is null)
        {
            db.Products.Add(new Product(incoming.Sku, incoming.Name, price.Value, incoming.Description, imageUrl));
            run.Created++;
            return;
        }

        bool changed = product.Name != incoming.Name.Trim()
            || product.UnitPrice != price.Value
            || product.Description != incoming.Description?.Trim()
            || product.ImageUrl != imageUrl
            || !product.IsActive;

        if (!changed)
        {
            run.Unchanged++;
            return;
        }

        product.Update(incoming.Name, price.Value, incoming.Description, imageUrl);
        product.Activate();
        run.Updated++;
    }
}
