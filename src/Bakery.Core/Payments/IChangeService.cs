namespace Bakery.Core.Payments;

public record ChangeItem(string Denomination, int Count);

public record ChangeBreakdown(decimal Change, IReadOnlyList<ChangeItem> Items);

/// <summary>
/// Calculates the change for a cash payment. Implemented by an HTTP client for the
/// separate Coin service; Core only knows this interface.
/// </summary>
public interface IChangeService
{
    Task<ChangeBreakdown> GetChangeAsync(decimal amountDue, decimal amountTendered, CancellationToken ct = default);
}

/// <summary>Thrown when a downstream service (like Coin) can't be reached or fails.</summary>
public class ExternalServiceException(string service, string message, Exception? inner = null)
    : Exception($"{service} is unavailable: {message}", inner)
{
    public string Service { get; } = service;
}
