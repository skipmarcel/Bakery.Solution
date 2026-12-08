using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Bakery.Tests.Api;

/// <summary>
/// The storefront is a static page in wwwroot; the site root should serve it as HTML.
/// </summary>
[TestClass]
public sealed class StorefrontTests
{
    [TestMethod]
    public async Task Root_ServesTheStorefrontPage()
    {
        // Serving a static file never touches the database, so no connection is configured.
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("Pim:ClientSecret", "unused");
            builder.UseSetting("Dam:ApiKey", "unused");
        });

        var response = await factory.CreateClient().GetAsync("/");
        var html = await response.Content.ReadAsStringAsync();

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.AreEqual("text/html", response.Content.Headers.ContentType?.MediaType);
        StringAssert.Contains(html, "/api/orders/quote");
    }
}
