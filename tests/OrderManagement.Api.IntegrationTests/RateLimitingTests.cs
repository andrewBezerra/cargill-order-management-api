using System.Net;
using OrderManagement.Api.IntegrationTests.Infrastructure;

namespace OrderManagement.Api.IntegrationTests;

[Trait("Type", "IntegrationTests")]
public sealed class RateLimitingTests(PostgresContainer postgres) : ApiTestBase(postgres)
{
    protected override IReadOnlyDictionary<string, string>? Settings => new Dictionary<string, string>
    {
        ["RateLimiting:WritesPerMinute"] = "2",
        ["RateLimiting:HealthChecksPerMinute"] = "2",
    };

    [Fact(DisplayName = "Anonymous health checks are rate-limited per client address")]
    public async Task AnonymousHealthChecks_AreRateLimitedPerClientAddress()
    {
        var client = Api.CreateClient();

        (await client.GetAsync("/health/ready", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await client.GetAsync("/health/ready", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        var limited = await client.GetAsync("/health/ready", Ct);

        limited.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
    }

    [Fact(DisplayName = "A rate-limited client that accepts no JSON gets a bare 429, not a 500")]
    public async Task ARejection_ForAClientThatAcceptsNoJson_IsABare429_NotAServerError()
    {
        var client = Api.CreateClient();
        client.DefaultRequestHeaders.Accept.ParseAdd("text/html");
        for (var i = 0; i < 2; i++)
        {
            await client.GetAsync("/health/live", Ct);
        }

        var limited = await client.GetAsync("/health/live", Ct);

        limited.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
    }

    [Fact(DisplayName = "Writes above the limit return 429 with Retry-After")]
    public async Task WritesAboveTheLimit_AreRejectedWith429AndRetryAfter()
    {
        var customer = NewCustomerId();
        var client = await Api.ClientForCustomerAsync(customer);

        (await PostOrderAsync(client, ExampleBody(customer))).StatusCode.ShouldBe(HttpStatusCode.Created);
        (await PostOrderAsync(client, ExampleBody(customer))).StatusCode.ShouldBe(HttpStatusCode.Created);
        var limited = await PostOrderAsync(client, ExampleBody(customer));

        limited.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        limited.Headers.RetryAfter.ShouldNotBeNull();
        (await ReadJsonAsync(limited))["code"]!.GetValue<string>().ShouldBe("request.rate_limited");
    }

    [Fact(DisplayName = "The rate limit is per customer, so one customer cannot exhaust another")]
    public async Task TheLimitIsPerCustomer_SoOneCustomerDoesNotExhaustAnother()
    {
        var first = NewCustomerId();
        var firstClient = await Api.ClientForCustomerAsync(first);
        for (var i = 0; i < 3; i++)
        {
            await PostOrderAsync(firstClient, ExampleBody(first));
        }

        var second = NewCustomerId();
        var response = await PostOrderAsync(await Api.ClientForCustomerAsync(second), ExampleBody(second));

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
    }
}
