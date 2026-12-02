using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using OrderManagement.Api.IntegrationTests.Infrastructure;
using OrderManagement.Domain.Orders;

namespace OrderManagement.Api.IntegrationTests;

[Trait("Type", "IntegrationTests")]
public sealed class OrderEndpointsTests(PostgresContainer postgres) : ApiTestBase(postgres)
{
    [Fact(DisplayName = "Getting another customer's order returns 404")]
    public async Task GetOrder_OfAnotherCustomer_IsNotFound()
    {
        var owner = NewCustomerId();
        var id = await PlaceExampleOrderAsync(await Api.ClientForCustomerAsync(owner), owner);
        var stranger = await Api.ClientForCustomerAsync(NewCustomerId());

        var response = await stranger.GetAsync($"/api/orders/{id}", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await ReadJsonAsync(response))["code"]!.GetValue<string>().ShouldBe("order.not_found");
    }

    [Fact(DisplayName = "An administrator can get any customer's order")]
    public async Task GetOrder_AsAdministrator_ReturnsAnyCustomersOrder()
    {
        var owner = NewCustomerId();
        var id = await PlaceExampleOrderAsync(await Api.ClientForCustomerAsync(owner), owner);
        var admin = await Api.ClientForAdminAsync();

        var response = await admin.GetAsync($"/api/orders/{id}", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Theory(DisplayName = "Getting an unknown or malformed order id returns 404")]
    [InlineData("ORD-99999999")]
    [InlineData("not-an-order")]
    public async Task GetOrder_UnknownOrMalformedId_IsNotFound(string id)
    {
        var client = await Api.ClientForCustomerAsync(NewCustomerId());

        (await client.GetAsync($"/api/orders/{id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact(DisplayName = "Listing returns only the customer's orders, newest first, paged")]
    public async Task ListOrders_ReturnsOnlyTheCustomersOrders_NewestFirst_Paged()
    {
        var customer = NewCustomerId();
        var client = await Api.ClientForCustomerAsync(customer);
        var ids = new List<string>();
        for (var i = 0; i < 3; i++)
        {
            ids.Add(await PlaceExampleOrderAsync(client, customer));
        }

        var other = NewCustomerId();
        await PlaceExampleOrderAsync(await Api.ClientForCustomerAsync(other), other);

        var firstPage = await client.GetFromJsonAsync<JsonObject>($"/api/orders?customerId={customer}&page=1&pageSize=2", Ct);
        var secondPage = await client.GetFromJsonAsync<JsonObject>($"/api/orders?customerId={customer}&page=2&pageSize=2", Ct);

        firstPage!["totalCount"]!.GetValue<int>().ShouldBe(3);
        firstPage["totalPages"]!.GetValue<int>().ShouldBe(2);
        firstPage["page"]!.GetValue<int>().ShouldBe(1);
        firstPage["pageSize"]!.GetValue<int>().ShouldBe(2);
        Ids(firstPage).ShouldBe([ids[2], ids[1]]);
        Ids(secondPage!).ShouldBe([ids[0]]);
    }

    [Fact(DisplayName = "Listing orders defaults to the first page of 20")]
    public async Task ListOrders_DefaultsToTheFirstPageOfTwenty()
    {
        var customer = NewCustomerId();
        var client = await Api.ClientForCustomerAsync(customer);

        var page = await client.GetFromJsonAsync<JsonObject>($"/api/orders?customerId={customer}", Ct);

        page!["page"]!.GetValue<int>().ShouldBe(1);
        page["pageSize"]!.GetValue<int>().ShouldBe(20);
        page["items"]!.AsArray().ShouldBeEmpty();
    }

    [Fact(DisplayName = "Listing another customer's orders returns 403")]
    public async Task ListOrders_OfAnotherCustomer_IsForbidden()
    {
        var client = await Api.ClientForCustomerAsync(NewCustomerId());

        var response = await client.GetAsync($"/api/orders?customerId={NewCustomerId()}", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await ReadJsonAsync(response))["code"]!.GetValue<string>().ShouldBe("order.list_forbidden");
    }

    [Theory(DisplayName = "Invalid paging parameters return 400")]
    [InlineData("page=0&pageSize=20")]
    [InlineData("page=1&pageSize=101")]
    [InlineData("page=1&pageSize=0")]
    public async Task ListOrders_InvalidPaging_IsABadRequest(string paging)
    {
        var customer = NewCustomerId();
        var client = await Api.ClientForCustomerAsync(customer);

        var response = await client.GetAsync($"/api/orders?customerId={customer}&{paging}", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await ReadJsonAsync(response))["errors"].ShouldNotBeNull();
    }

    [Fact(DisplayName = "Listing orders without customerId returns 400")]
    public async Task ListOrders_WithoutCustomerId_IsABadRequest()
    {
        var client = await Api.ClientForCustomerAsync(NewCustomerId());

        (await client.GetAsync("/api/orders", Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact(DisplayName = "Cancelling a pending order works, and repeating it is harmless")]
    public async Task CancelOrder_APendingOrder_CancelsIt_AndRepeatingIsHarmless()
    {
        var customer = NewCustomerId();
        var client = await Api.ClientForCustomerAsync(customer);
        var id = await PlaceExampleOrderAsync(client, customer);

        var first = await client.PostAsync($"/api/orders/{id}/cancel", null, Ct);
        var second = await client.PostAsync($"/api/orders/{id}/cancel", null, Ct);

        first.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ReadJsonAsync(first))["status"]!.GetValue<string>().ShouldBe("Cancelled");
        second.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ReadJsonAsync(second))["status"]!.GetValue<string>().ShouldBe("Cancelled");
    }

    [Fact(DisplayName = "A confirmed order can be cancelled")]
    public async Task CancelOrder_AConfirmedOrder_IsAllowed()
    {
        var customer = NewCustomerId();
        var client = await Api.ClientForCustomerAsync(customer);
        var id = await PlaceExampleOrderAsync(client, customer);
        await MoveToAsync(id, OrderStatus.Confirmed);

        var response = await client.PostAsync($"/api/orders/{id}/cancel", null, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Theory(DisplayName = "Cancelling a shipped or delivered order returns 409")]
    [InlineData(OrderStatus.Shipped)]
    [InlineData(OrderStatus.Delivered)]
    public async Task CancelOrder_AfterShipping_IsAConflict(OrderStatus status)
    {
        var customer = NewCustomerId();
        var client = await Api.ClientForCustomerAsync(customer);
        var id = await PlaceExampleOrderAsync(client, customer);
        await MoveToAsync(id, status);

        var response = await client.PostAsync($"/api/orders/{id}/cancel", null, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        var problem = await ReadJsonAsync(response);
        problem["code"]!.GetValue<string>().ShouldBe("order.not_cancellable");
        problem["detail"]!.GetValue<string>().ShouldContain(status.ToString());
    }

    [Fact(DisplayName = "Cancelling another customer's order returns 404 and changes nothing")]
    public async Task CancelOrder_OfAnotherCustomer_IsNotFound_AndLeavesItUntouched()
    {
        var owner = NewCustomerId();
        var id = await PlaceExampleOrderAsync(await Api.ClientForCustomerAsync(owner), owner);
        var stranger = await Api.ClientForCustomerAsync(NewCustomerId());

        var response = await stranger.PostAsync($"/api/orders/{id}/cancel", null, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await StatusOfAsync(id)).ShouldBe(OrderStatus.Pending);
    }

    /// <summary>Fulfilment has no endpoint (outside the brief), so tests move orders through the domain directly.</summary>
    private Task MoveToAsync(string id, OrderStatus target) =>
        Api.WithDbAsync(async db =>
        {
            OrderNumber.TryParse(id, out var number).ShouldBeTrue();
            var order = await db.Orders.Include(o => o.Items).SingleAsync(o => o.Number == number, Ct);
            var now = DateTimeOffset.UtcNow;
            if (target >= OrderStatus.Confirmed)
            {
                order.Confirm(now).IsSuccess.ShouldBeTrue();
            }

            if (target >= OrderStatus.Shipped)
            {
                order.Ship(now).IsSuccess.ShouldBeTrue();
            }

            if (target >= OrderStatus.Delivered)
            {
                order.Deliver(now).IsSuccess.ShouldBeTrue();
            }

            await db.SaveChangesAsync(Ct);
        });

    private Task<OrderStatus> StatusOfAsync(string id) =>
        Api.WithDbAsync(async db =>
        {
            OrderNumber.TryParse(id, out var number).ShouldBeTrue();
            return await db.Orders.Where(o => o.Number == number).Select(o => o.Status).SingleAsync(Ct);
        });

    private static List<string> Ids(JsonObject page) =>
        [.. page["items"]!.AsArray().Select(item => item!["id"]!.GetValue<string>())];
}
