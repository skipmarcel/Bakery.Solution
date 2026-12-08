namespace Bakery.Infrastructure.Pim;

public enum SyncStatus { Running, Succeeded, Failed }

/// <summary>
/// An audit record of one PIM sync: when it ran, what it changed, and any problems.
/// The last successful run's start time drives the next incremental sync.
/// </summary>
public class SyncRun
{
    public const int MaxIssues = 200;

    public int Id { get; private set; }
    public DateTimeOffset StartedAt { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }
    public SyncStatus Status { get; private set; }
    public bool IsFullSync { get; private set; }
    public DateTimeOffset? ChangesSince { get; private set; }

    public int Created { get; set; }
    public int Updated { get; set; }
    public int Unchanged { get; set; }
    public int Deactivated { get; set; }
    public int Skipped { get; set; }
    public int Failed { get; set; }

    public string? Error { get; private set; }

    /// <summary>Per-product problems, e.g. "SEASONAL-PIE: no USD price". Stored as a JSON column.</summary>
    public List<string> Issues { get; private set; } = [];

    private SyncRun() { } // for EF Core

    public SyncRun(DateTimeOffset startedAt, DateTimeOffset? changesSince)
    {
        StartedAt = startedAt;
        ChangesSince = changesSince;
        IsFullSync = changesSince is null;
        Status = SyncStatus.Running;
    }

    public void AddIssue(string sku, string message)
    {
        if (Issues.Count < MaxIssues)
            Issues.Add($"{sku}: {message}");
    }

    public void Succeed(DateTimeOffset at) { Status = SyncStatus.Succeeded; CompletedAt = at; }

    public void Fail(DateTimeOffset at, string error) { Status = SyncStatus.Failed; CompletedAt = at; Error = error; }
}
