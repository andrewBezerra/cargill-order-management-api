using System.Net;
using System.Net.Http.Headers;
using System.Text;
using OrderManagement.Api.IntegrationTests.Infrastructure;
using OrderManagement.Api.Security;

namespace OrderManagement.Api.IntegrationTests;

[Trait("Type", "IntegrationTests")]
public sealed class SecurityAndErrorTests(PostgresContainer postgres) : ApiTestBase(postgres)
{
    [Theory(DisplayName = "Every API endpoint requires a token")]
    [InlineData("GET", "/api/orders/ORD-10001")]
    [InlineData("GET", "/api/orders?customerId=CUST-1001")]
    [InlineData("POST", "/api/orders")]
    [InlineData("POST", "/api/orders/ORD-10001/cancel")]
    [InlineData("GET", "/api/products")]
    public async Task EveryEndpoint_RequiresAToken(string method, string path)
    {
        var client = Api.CreateClient();

        var response = await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), path), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact(DisplayName = "A tampered token returns 401")]
    public async Task ATamperedToken_IsRejected()
    {
        var client = await Api.ClientForCustomerAsync(NewCustomerId());
        var token = client.DefaultRequestHeaders.Authorization!.Parameter!;
        var parts = token.Split('.');
        var forgedPayload = Convert.ToBase64String(Encoding.UTF8.GetBytes("{\"sub\":\"x\",\"customer_id\":\"CUST-1001\",\"role\":\"admin\"}"))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", $"{parts[0]}.{forgedPayload}.{parts[2]}");

        (await client.GetAsync("/api/products", Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact(DisplayName = "Malformed JSON returns 400 without parser details")]
    public async Task MalformedJson_IsABadRequest_WithoutParserDetails()
    {
        var client = await Api.ClientForCustomerAsync(NewCustomerId());
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/orders")
        {
            Content = new StringContent("{\"customerId\": \"CUST-1001\", \"items\": [ { \"quantity\": \"two\" } ]", Encoding.UTF8, "application/json"),
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());

        var response = await client.SendAsync(request, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var raw = await response.Content.ReadAsStringAsync(Ct);
        raw.ShouldContain("request.malformed");
        raw.ShouldNotContain("System.");
        raw.ShouldNotContain("JsonException");
        raw.ShouldNotContain("   at ");
    }

    [Fact(DisplayName = "Responses carry the security headers")]
    public async Task Responses_CarrySecurityHeaders()
    {
        var client = await Api.ClientForCustomerAsync(NewCustomerId());

        var response = await client.GetAsync("/api/products", Ct);

        response.Headers.GetValues("X-Content-Type-Options").ShouldBe(["nosniff"]);
        response.Headers.GetValues("X-Frame-Options").ShouldBe(["DENY"]);
        response.Headers.GetValues("Content-Security-Policy").Single().ShouldContain("default-src 'none'");
        response.Headers.CacheControl!.NoStore.ShouldBeTrue();
    }

    [Fact(DisplayName = "A body over the default 100 KB limit returns 413")]
    public async Task OversizedBodies_AreRejected()
    {
        var client = await Api.ClientForCustomerAsync(NewCustomerId());
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/orders")
        {
            Content = new StringContent(new string(' ', (int)RequestLimitsOptions.DefaultMaxBodyBytes) + "{}", Encoding.UTF8, "application/json"),
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());

        var response = await client.SendAsync(request, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.RequestEntityTooLarge);
    }

    [Fact(DisplayName = "An oversized body from a client that accepts no JSON returns 413, not 500")]
    public async Task OversizedBodies_FromAClientThatAcceptsNoJson_StillGet413_NotAServerError()
    {
        var client = await Api.ClientForCustomerAsync(NewCustomerId());
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/orders")
        {
            Content = new StringContent(new string(' ', (int)RequestLimitsOptions.DefaultMaxBodyBytes) + "{}", Encoding.UTF8, "application/json"),
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        request.Headers.Accept.ParseAdd("text/html");

        var response = await client.SendAsync(request, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.RequestEntityTooLarge);
    }

    [Fact(DisplayName = "A foreign Host header returns 400, blocking DNS rebinding in Development")]
    public async Task AForeignHostHeader_IsRejected_SoDnsRebindingCannotReachTheDevApi()
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/dev/token")
        {
            Content = new StringContent("{\"role\":\"admin\"}", Encoding.UTF8, "application/json"),
        };
        request.Headers.Host = "attacker.example";

        var response = await Api.CreateClient().SendAsync(request, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync(Ct)).ShouldNotContain("accessToken");
    }

    [Fact(DisplayName = "The dev token endpoint requires a valid customerId")]
    public async Task DevToken_ForACustomer_RequiresAValidCustomerId()
    {
        var client = Api.CreateClient();

        var response = await client.PostAsync(
            "/api/dev/token",
            new StringContent("{\"customerId\":\"not valid\"}", Encoding.UTF8, "application/json"),
            Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Theory(DisplayName = "Health checks, Swagger UI and the OpenAPI document are anonymous")]
    [InlineData("/health/live")]
    [InlineData("/health/ready")]
    [InlineData("/swagger/index.html")]
    [InlineData("/openapi/v1.json")]
    public async Task PublicPages_AreAnonymous(string path)
    {
        var response = await Api.CreateClient().GetAsync(path, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }
}
