using System.Net;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using OrderManagement.Api.IntegrationTests.Infrastructure;

namespace OrderManagement.Api.IntegrationTests;

/// <summary>The brief's example request and response, checked field by field on the raw JSON.</summary>
[Trait("Type", "IntegrationTests")]
public sealed partial class ContractTests(PostgresContainer postgres) : ApiTestBase(postgres)
{
    [Fact(DisplayName = "The brief's example request returns the brief's example response")]
    public async Task CreateOrder_TheBriefsExample_ReturnsTheBriefsResponse()
    {
        var customer = NewCustomerId();
        var client = await Api.ClientForCustomerAsync(customer);

        var response = await PostOrderAsync(client, ExampleBody(customer));

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var raw = await response.Content.ReadAsStringAsync(Ct);
        var body = JsonNode.Parse(raw)!.AsObject();

        body.Select(property => property.Key).ShouldBe(["id", "customerId", "status", "totalAmount", "createdAt", "items"]);
        OrderNumberFormat().IsMatch(body["id"]!.GetValue<string>()).ShouldBeTrue();
        body["customerId"]!.GetValue<string>().ShouldBe(customer);
        body["status"]!.GetValue<string>().ShouldBe("Pending");
        raw.ShouldContain("\"totalAmount\":150.00");
        UtcTimestampFormat().IsMatch(body["createdAt"]!.GetValue<string>()).ShouldBeTrue(body["createdAt"]!.ToJsonString());

        var items = body["items"]!.AsArray();
        items.Count.ShouldBe(2);
        items[0]!.AsObject().Select(property => property.Key).ShouldBe(["productId", "quantity", "unitPrice", "subtotal"]);
        raw.ShouldContain("{\"productId\":\"PROD-001\",\"quantity\":2,\"unitPrice\":50.00,\"subtotal\":100.00}");
        raw.ShouldContain("{\"productId\":\"PROD-002\",\"quantity\":1,\"unitPrice\":50.00,\"subtotal\":50.00}");

        response.Headers.Location!.ToString().ShouldBe($"/api/orders/{body["id"]}");
    }

    [Fact(DisplayName = "Prices sent by the client are ignored; the server prices the order")]
    public async Task CreateOrder_PricesSentByTheClient_AreIgnored()
    {
        var customer = NewCustomerId();
        var client = await Api.ClientForCustomerAsync(customer);
        var body = new
        {
            customerId = customer,
            totalAmount = 1,
            items = new[] { new { productId = "PROD-001", quantity = 2, unitPrice = 0.01m } },
        };

        var response = await PostOrderAsync(client, body);

        (await ReadJsonAsync(response))["totalAmount"]!.GetValue<decimal>().ShouldBe(100.00m);
    }

    [Fact(DisplayName = "Getting an order returns exactly what creating it returned")]
    public async Task GetOrder_ReturnsTheSameRepresentationAsCreate()
    {
        var customer = NewCustomerId();
        var client = await Api.ClientForCustomerAsync(customer);
        var created = await (await PostOrderAsync(client, ExampleBody(customer))).Content.ReadAsStringAsync(Ct);
        var id = JsonNode.Parse(created)!["id"]!.GetValue<string>();

        var fetched = await client.GetStringAsync($"/api/orders/{id}", Ct);

        fetched.ShouldBe(created);
    }

    [GeneratedRegex(@"^ORD-\d{5,}\z")]
    private static partial Regex OrderNumberFormat();

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(\.\d{1,7})?Z\z")]
    private static partial Regex UtcTimestampFormat();
}
