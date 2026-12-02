using System.Net;
using System.Text;
using OrderManagement.Api.IntegrationTests.Infrastructure;

namespace OrderManagement.Api.IntegrationTests;

/// <summary>The body size limit comes from configuration (<c>RequestLimits:MaxBodyBytes</c>).</summary>
[Trait("Type", "IntegrationTests")]
public sealed class RequestLimitsTests(PostgresContainer postgres) : ApiTestBase(postgres)
{
    private const int Limit = 1024;

    protected override IReadOnlyDictionary<string, string>? Settings => new Dictionary<string, string>
    {
        ["RequestLimits:MaxBodyBytes"] = Limit.ToString(System.Globalization.CultureInfo.InvariantCulture),
    };

    [Fact(DisplayName = "A configured limit replaces the default")]
    public async Task AConfiguredLimit_ReplacesTheDefault()
    {
        var client = await Api.ClientForCustomerAsync(NewCustomerId());

        var response = await PostRawAsync(client, new string(' ', Limit + 1));

        response.StatusCode.ShouldBe(HttpStatusCode.RequestEntityTooLarge);
        (await ReadJsonAsync(response))["code"]!.GetValue<string>().ShouldBe("request.too_large");
    }

    [Fact(DisplayName = "A body of exactly the limit is not refused for its size")]
    public async Task ABodyOfExactlyTheLimit_IsNotRefusedForItsSize()
    {
        var customer = NewCustomerId();
        var client = await Api.ClientForCustomerAsync(customer);
        var body = $"{{\"customerId\":\"{customer}\",\"items\":[{{\"productId\":\"PROD-001\",\"quantity\":1}}]}}";

        var response = await PostRawAsync(client, body.PadRight(Limit));

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    private static Task<HttpResponseMessage> PostRawAsync(HttpClient client, string body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/orders")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        return client.SendAsync(request, Ct);
    }
}
