using Bakery.Api.Security;
using Bakery.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Bakery.Infrastructure.Pim;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Bakery.Api.Controllers;

public record SyncRunResponse(
    int Id, string Status, bool IsFullSync, DateTimeOffset StartedAt, DateTimeOffset? CompletedAt, DateTimeOffset? ChangesSince,
    int Created, int Updated, int Unchanged, int Deactivated, int Skipped, int Failed,
    string? Error, IReadOnlyList<string> Issues)
{
    public static SyncRunResponse From(SyncRun r) => new(
        r.Id, r.Status.ToString(), r.IsFullSync, r.StartedAt, r.CompletedAt, r.ChangesSince,
        r.Created, r.Updated, r.Unchanged, r.Deactivated, r.Skipped, r.Failed, r.Error, r.Issues);
}

/// <summary>
/// Admin endpoints for the PIM product sync. All require the admin API key.
/// </summary>
[ApiController]
[Authorize(Policy = ApiKeyAuthenticationHandler.AdminPolicy)]
[Route("api/admin/pim-sync")]
public class PimSyncController(ProductSyncService sync, BakeryDbContext db) : ControllerBase
{
    /// <summary>Runs a sync now. full=true re-imports everything; otherwise only changes since the last successful sync.</summary>
    [HttpPost]
    public async Task<SyncRunResponse> Run([FromQuery] bool full, CancellationToken ct) =>
        SyncRunResponse.From(await sync.SyncAsync(full, ct));

    /// <summary>The 20 most recent sync runs, newest first.</summary>
    [HttpGet("runs")]
    public async Task<IEnumerable<SyncRunResponse>> Runs(CancellationToken ct) =>
        (await db.SyncRuns.AsNoTracking().OrderByDescending(r => r.Id).Take(20).ToListAsync(ct))
            .Select(SyncRunResponse.From);
}
