using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Bakery.Core;
using Microsoft.Extensions.Options;

namespace Bakery.Infrastructure.Pim;

/// <summary>
/// Gets and caches the PIM's OAuth access token. Exposed as a singleton so every
/// PIM request shares one token until it's close to expiring.
/// </summary>
public class PimTokenProvider(IHttpClientFactory httpClientFactory, IOptions<PimOptions> options, TimeProvider clock)
{
    public const string HttpClientName = "pim-auth";

    private readonly SemaphoreSlim _lock = new(1, 1);
    private string? _token;
    private DateTimeOffset _expiresAt;

    public async Task<string> GetTokenAsync(bool forceRefresh, CancellationToken ct)
    {
        if (!forceRefresh && _token is not null && clock.GetUtcNow() < _expiresAt)
            return _token;

        // Only one request fetches a new token; the others wait and reuse it.
        await _lock.WaitAsync(ct);
        try
        {
            if (!forceRefresh && _token is not null && clock.GetUtcNow() < _expiresAt)
                return _token;

            var o = options.Value;
            using var request = new HttpRequestMessage(HttpMethod.Post, "api/oauth/v1/token")
            {
                Content = new FormUrlEncodedContent([new("grant_type", "client_credentials")]),
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Basic",
                Convert.ToBase64String(Encoding.UTF8.GetBytes($"{o.ClientId}:{o.ClientSecret}")));

            var http = httpClientFactory.CreateClient(HttpClientName);
            using var response = await http.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
                throw new ExternalServiceException("PIM", $"authentication failed with HTTP {(int)response.StatusCode}.");

            var body = await response.Content.ReadFromJsonAsync<PimTokenResponse>(ct)
                ?? throw new ExternalServiceException("PIM", "authentication returned an empty response.");

            _token = body.AccessToken;
            _expiresAt = clock.GetUtcNow().AddSeconds(body.ExpiresIn - 60); // refresh a minute early
            return _token;
        }
        finally
        {
            _lock.Release();
        }
    }
}

/// <summary>
/// HTTP middleware for outgoing PIM calls: adds "Authorization: Bearer {token}", and
/// if the PIM answers 401 (token revoked or expired early) gets a new token and retries once.
/// </summary>
public class PimAuthHandler(PimTokenProvider tokens) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await tokens.GetTokenAsync(false, ct));
        var response = await base.SendAsync(request, ct);

        if (response.StatusCode != System.Net.HttpStatusCode.Unauthorized)
            return response;

        response.Dispose();
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await tokens.GetTokenAsync(true, ct));
        return await base.SendAsync(request, ct);
    }
}
