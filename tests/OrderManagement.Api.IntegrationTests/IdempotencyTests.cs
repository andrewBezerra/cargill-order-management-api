using System.Net;
using Microsoft.EntityFrameworkCore;
using OrderManagement.Api.IntegrationTests.Infrastructure;
using OrderManagement.Domain.Customers;

namespace OrderManagement.Api.IntegrationTests;

/// <summary>"Repeated requests must not create duplicate orders."</summary>
[Trait("Type", "IntegrationTests")]
public sealed class IdempotencyTests(PostgresContainer postgres) : ApiTestBase(postgres)
{
    [Fact(DisplayName = "Posting the same Idempotency-Key returns the same order")]
    public async Task RepeatingARequestWithTheSameKey_ReturnsTheSameOrder_AndCreatesOnlyOne()
    {
        var customer = NewCustomerId();
        var client = await Api.ClientForCustomerAsync(customer);
        var key = Guid.NewGuid().ToString();

        var first = await PostOrderAsync(client, ExampleBody(customer), key);
        var second = await PostOrderAsync(client, ExampleBody(customer), key);

        first.StatusCode.ShouldBe(HttpStatusCode.Created);
        second.StatusCode.ShouldBe(HttpStatusCode.Created);
        first.Headers.Contains("Idempotent-Replayed").ShouldBeFalse();
        second.Headers.GetValues("Idempotent-Replayed").ShouldBe(["true"]);
        (await second.Content.ReadAsStringAsync(Ct)).ShouldBe(await first.Content.ReadAsStringAsync(Ct));
        (await OrdersOfAsync(customer)).ShouldBe(1);
    }

    [Fact(DisplayName = "Reusing an Idempotency-Key with a different body returns 422")]
    public async Task ReusingAKeyWithADifferentBody_IsUnprocessable()
    {
        var customer = NewCustomerId();
        var client = await Api.ClientForCustomerAsync(customer);
        var key = Guid.NewGuid().ToString();
        await PostOrderAsync(client, ExampleBody(customer), key);

        var different = new { customerId = customer, items = new[] { new { productId = "PROD-003", quantity = 1 } } };
        var response = await PostOrderAsync(client, different, key);

        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await ReadJsonAsync(response))["code"]!.GetValue<string>().ShouldBe("idempotency.key_reused");
        (await OrdersOfAsync(customer)).ShouldBe(1);
    }

    [Fact(DisplayName = "A failed request does not consume its Idempotency-Key")]
    public async Task AFailedRequest_DoesNotConsumeTheKey()
    {
        var customer = NewCustomerId();
        var client = await Api.ClientForCustomerAsync(customer);
        var key = Guid.NewGuid().ToString();
        var outOfStock = new { customerId = customer, items = new[] { new { productId = "PROD-004", quantity = 1 } } };
        (await PostOrderAsync(client, outOfStock, key)).StatusCode.ShouldBe(HttpStatusCode.Conflict);

        var response = await PostOrderAsync(client, ExampleBody(customer), key);

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact(DisplayName = "Creating an order without an Idempotency-Key returns 400")]
    public async Task WithoutTheHeader_TheRequestIsRejected()
    {
        var customer = NewCustomerId();
        var client = await Api.ClientForCustomerAsync(customer);

        var response = await client.PostAsync("/api/orders", System.Net.Http.Json.JsonContent.Create(ExampleBody(customer)), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(response))["errors"]!["idempotency-Key"].ShouldNotBeNull();
        (await OrdersOfAsync(customer)).ShouldBe(0);
    }

    [Fact(DisplayName = "Concurrent requests with the same Idempotency-Key create exactly one order")]
    public async Task ConcurrentRequestsWithTheSameKey_CreateExactlyOneOrder()
    {
        var customer = NewCustomerId();
        var client = await Api.ClientForCustomerAsync(customer);
        var key = Guid.NewGuid().ToString();

        var responses = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => PostOrderAsync(client, ExampleBody(customer), key)));

        (await OrdersOfAsync(customer)).ShouldBe(1);
        responses.ShouldAllBe(r => r.StatusCode == HttpStatusCode.Created || r.StatusCode == HttpStatusCode.Conflict);
        responses.Count(r => r.StatusCode == HttpStatusCode.Created && !r.Headers.Contains("Idempotent-Replayed")).ShouldBe(1);
        foreach (var conflict in responses.Where(r => r.StatusCode == HttpStatusCode.Conflict))
        {
            (await ReadJsonAsync(conflict))["code"]!.GetValue<string>().ShouldBe("idempotency.concurrent_request");
        }
    }

    [Fact(DisplayName = "The same Idempotency-Key from two customers creates two orders")]
    public async Task TheSameKeyFromTwoCustomers_CreatesTwoOrders()
    {
        var key = Guid.NewGuid().ToString();
        var first = NewCustomerId();
        var second = NewCustomerId();

        (await PostOrderAsync(await Api.ClientForCustomerAsync(first), ExampleBody(first), key)).StatusCode.ShouldBe(HttpStatusCode.Created);
        var response = await PostOrderAsync(await Api.ClientForCustomerAsync(second), ExampleBody(second), key);

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        response.Headers.Contains("Idempotent-Replayed").ShouldBeFalse();
    }

    private Task<int> OrdersOfAsync(string customer) =>
        Api.WithDbAsync(db => db.Orders.CountAsync(o => o.CustomerId == CustomerId.Create(customer), Ct));
}
