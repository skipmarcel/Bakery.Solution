namespace Bakery.Core;

/// <summary>Thrown when a downstream service (Coin, the PIM, the DAM) can't be reached or fails.</summary>
public class ExternalServiceException(string service, string message, Exception? inner = null)
    : Exception($"{service} is unavailable: {message}", inner)
{
    public string Service { get; } = service;
}
