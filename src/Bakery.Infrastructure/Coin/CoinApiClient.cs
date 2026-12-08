using Bakery.Core;
using System.Net;
using System.Net.Http.Json;
using Bakery.Core.Payments;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace Bakery.Infrastructure.Coin;

/// <summary>
/// Typed HttpClient for the Coin change-making service. All HTTP details live here;
/// the rest of Bakery just calls IChangeService.GetChangeAsync.
/// </summary>
public class CoinApiClient(HttpClient http, ILogger<CoinApiClient> logger) : IChangeService
{
    private const string ServiceName = "Coin service";

    // Shapes of Coin's JSON. Private: they're Coin's contract, not Bakery's.
    private record ChangeRequest(decimal AmountDue, decimal AmountTendered);
    private record ChangeResponse(decimal Change, List<ChangeResponseItem> Breakdown);
    private record ChangeResponseItem(string Denomination, int ValueInCents, int Count);

    public async Task<ChangeBreakdown> GetChangeAsync(decimal amountDue, decimal amountTendered, CancellationToken ct = default)
    {
        HttpResponseMessage response;
        try
        {
            response = await http.PostAsJsonAsync("api/change", new ChangeRequest(amountDue, amountTendered), ct);
        }
        catch (Exception ex) when ((ex is HttpRequestException or TaskCanceledException) && !ct.IsCancellationRequested)
        {
            // Connection refused, DNS failure, or timeout (after the resilience handler's retries).
            logger.LogError(ex, "Could not reach {Service}", ServiceName);
            throw new ExternalServiceException(ServiceName, "the request failed or timed out.", ex);
        }

        using (response)
        {
            if (response.StatusCode == HttpStatusCode.BadRequest)
            {
                // Coin rejected the amounts: that's a caller error, so surface it as one.
                var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(ct);
                throw new ArgumentException(problem?.Detail ?? "The payment amounts were rejected.");
            }

            if (!response.IsSuccessStatusCode)
            {
                logger.LogError("{Service} returned {StatusCode}", ServiceName, (int)response.StatusCode);
                throw new ExternalServiceException(ServiceName, $"it returned HTTP {(int)response.StatusCode}.");
            }

            var body = await response.Content.ReadFromJsonAsync<ChangeResponse>(ct)
                ?? throw new ExternalServiceException(ServiceName, "it returned an empty response.");

            return new ChangeBreakdown(body.Change, body.Breakdown.Select(i => new ChangeItem(i.Denomination, i.Count)).ToList());
        }
    }
}
