using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace Bakery.Api.Security;

/// <summary>Settings for the admin API key ("AdminApi" config section).</summary>
public class AdminApiOptions
{
    public const string SectionName = "AdminApi";

    /// <summary>
    /// The key clients must send in the X-Api-Key header. If this is empty, protected
    /// endpoints reject every request (fail closed), never accept every request.
    /// </summary>
    public string Key { get; set; } = string.Empty;
}

/// <summary>
/// Authenticates requests that carry the admin key in an X-Api-Key header.
/// Endpoints opt in with [Authorize(Policy = ApiKeyAuthenticationHandler.AdminPolicy)].
/// </summary>
public class ApiKeyAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> schemeOptions,
    ILoggerFactory logger,
    UrlEncoder encoder,
    IOptions<AdminApiOptions> adminOptions)
    : AuthenticationHandler<AuthenticationSchemeOptions>(schemeOptions, logger, encoder)
{
    public const string SchemeName = "ApiKey";
    public const string HeaderName = "X-Api-Key";
    public const string AdminPolicy = "Admin";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(HeaderName, out var provided) || string.IsNullOrEmpty(provided))
            return Task.FromResult(AuthenticateResult.NoResult()); // no key sent: anonymous

        var expected = adminOptions.Value.Key;
        if (string.IsNullOrEmpty(expected))
        {
            Logger.LogWarning("Rejected an admin request: AdminApi:Key is not configured");
            return Task.FromResult(AuthenticateResult.Fail("Admin API is not configured."));
        }

        if (!KeysMatch(provided.ToString(), expected))
            return Task.FromResult(AuthenticateResult.Fail("Invalid API key."));

        var identity = new ClaimsIdentity([new Claim(ClaimTypes.Name, "admin"), new Claim(ClaimTypes.Role, "admin")], SchemeName);
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName)));
    }

    /// <summary>
    /// Constant-time comparison: takes the same time however many characters match,
    /// so response timing can't be used to guess the key one character at a time.
    /// </summary>
    private static bool KeysMatch(string provided, string expected) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(provided), Encoding.UTF8.GetBytes(expected));
}
