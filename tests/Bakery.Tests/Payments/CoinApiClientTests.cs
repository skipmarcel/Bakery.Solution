using Bakery.Core;
using System.Net;
using System.Text;
using Bakery.Core.Payments;
using Bakery.Infrastructure.Coin;
using Microsoft.Extensions.Logging.Abstractions;

namespace Bakery.Tests.Payments;

[TestClass]
public class CoinApiClientTests
{
    /// <summary>
    /// Replaces the network: every request gets the response this function returns,
    /// and the last request is kept so tests can inspect what was sent.
    /// </summary>
    private sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public string? LastRequestBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            LastRequestBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
            return respond(request);
        }
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static CoinApiClient CreateClient(FakeHandler handler) =>
        new(new HttpClient(handler) { BaseAddress = new Uri("http://coin.test/") }, NullLogger<CoinApiClient>.Instance);

    [TestMethod]
    public async Task Success_MapsCoinResponse()
    {
        var handler = new FakeHandler(_ => Json(HttpStatusCode.OK,
            """{"change":0.35,"breakdown":[{"denomination":"Quarter","valueInCents":25,"count":1},{"denomination":"Dime","valueInCents":10,"count":1}]}"""));

        var result = await CreateClient(handler).GetChangeAsync(9.65m, 10.00m);

        Assert.AreEqual(0.35m, result.Change);
        Assert.AreEqual(2, result.Items.Count);
        Assert.AreEqual(new ChangeItem("Quarter", 1), result.Items[0]);
        StringAssert.Contains(handler.LastRequestBody, "\"amountDue\":9.65");
    }

    [TestMethod]
    public async Task BadRequest_BecomesArgumentException_WithCoinsMessage()
    {
        var handler = new FakeHandler(_ => Json(HttpStatusCode.BadRequest,
            """{"title":"Invalid request","status":400,"detail":"Amount tendered is less than the amount due."}"""));

        var ex = await Assert.ThrowsExactlyAsync<ArgumentException>(() => CreateClient(handler).GetChangeAsync(10m, 5m));

        Assert.AreEqual("Amount tendered is less than the amount due.", ex.Message);
    }

    [TestMethod]
    public async Task ServerError_BecomesExternalServiceException()
    {
        var handler = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError));

        await Assert.ThrowsExactlyAsync<ExternalServiceException>(() => CreateClient(handler).GetChangeAsync(1m, 2m));
    }

    [TestMethod]
    public async Task ConnectionFailure_BecomesExternalServiceException()
    {
        var handler = new FakeHandler(_ => throw new HttpRequestException("Connection refused"));

        await Assert.ThrowsExactlyAsync<ExternalServiceException>(() => CreateClient(handler).GetChangeAsync(1m, 2m));
    }
}
