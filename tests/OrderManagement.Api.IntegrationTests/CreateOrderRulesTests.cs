using System.Net;
using Microsoft.EntityFrameworkCore;
using OrderManagement.Api.IntegrationTests.Infrastructure;
using OrderManagement.Domain.Products;

namespace OrderManagement.Api.IntegrationTests;

/// <summary>Business rules and validation of order creation, through the real HTTP pipeline.</summary>
[Trait("Type", "IntegrationTests")]
public sealed class CreateOrderRulesTests(PostgresContainer postgres) : ApiTestBase(postgres)
{
    [Fact(DisplayName = "An order without items returns 400 naming the items field")]
    public async Task CreateOrder_WithoutItems_IsABadRequestNamingTheField()
    {
        var customer = NewCustomerId();
        var client = await Api.ClientForCustomerAsync(customer);

        var response = await PostOrderAsync(client, new { customerId = customer, items = Array.Empty<object>() });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var problem = await ReadJsonAsync(response);
        problem["code"]!.GetValue<string>().ShouldBe("request.invalid");
        problem["errors"]!["items"]![0]!.GetValue<string>().ShouldBe("An order must contain at least one item.");
        problem["traceId"].ShouldNotBeNull();
    }

    [Fact(DisplayName = "The same product twice in one order returns 400")]
    public async Task CreateOrder_WithTheSameProductTwice_IsABadRequest()
    {
        var customer = NewCustomerId();
        var client = await Api.ClientForCustomerAsync(customer);
        var body = new { customerId = customer, items = new[] { new { productId = "PROD-001", quantity = 1 }, new { productId = "PROD-001", quantity = 1 } } };

        (await PostOrderAsync(client, body)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact(DisplayName = "An invalid quantity is reported under its item path")]
    public async Task CreateOrder_WithAnInvalidQuantity_ReportsTheItemPath()
    {
        var customer = NewCustomerId();
        var client = await Api.ClientForCustomerAsync(customer);
        var body = new { customerId = customer, items = new[] { new { productId = "PROD-001", quantity = 0 } } };

        var problem = await ReadJsonAsync(await PostOrderAsync(client, body));

        problem["errors"]!["items[0].quantity"].ShouldNotBeNull();
    }

    [Fact(DisplayName = "Ordering an unknown product returns 422 product.not_found")]
    public async Task CreateOrder_UnknownProduct_IsUnprocessable()
    {
        var customer = NewCustomerId();
        var client = await Api.ClientForCustomerAsync(customer);
        var body = new { customerId = customer, items = new[] { new { productId = "PROD-999", quantity = 1 } } };

        var response = await PostOrderAsync(client, body);

        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await ReadJsonAsync(response))["code"]!.GetValue<string>().ShouldBe("product.not_found");
    }

    [Fact(DisplayName = "Ordering an inactive product returns 422 product.unavailable")]
    public async Task CreateOrder_InactiveProduct_IsUnprocessable()
    {
        var customer = NewCustomerId();
        var client = await Api.ClientForCustomerAsync(customer);
        var body = new { customerId = customer, items = new[] { new { productId = "PROD-005", quantity = 1 } } };

        var response = await PostOrderAsync(client, body);

        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await ReadJsonAsync(response))["code"]!.GetValue<string>().ShouldBe("product.unavailable");
    }

    [Fact(DisplayName = "Ordering more than the stock returns 409 and creates no order")]
    public async Task CreateOrder_OutOfStock_IsAConflict_AndNoOrderIsCreated()
    {
        var customer = NewCustomerId();
        var client = await Api.ClientForCustomerAsync(customer);
        var body = new { customerId = customer, items = new[] { new { productId = "PROD-004", quantity = 1 } } };

        var response = await PostOrderAsync(client, body);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ReadJsonAsync(response))["code"]!.GetValue<string>().ShouldBe("stock.insufficient");
        (await Api.WithDbAsync(db => db.Orders.CountAsync(o => o.CustomerId == Domain.Customers.CustomerId.Create(customer), Ct))).ShouldBe(0);
    }

    [Fact(DisplayName = "Stock is validated, not reserved: the last unit can be ordered twice")]
    public async Task CreateOrder_StockIsValidatedNotReserved_SoTheLastUnitCanBeOrderedTwice()
    {
        // Documents the accepted limitation (ADR 0006, assumptions document): orders check stock but do not
        // decrement it, so the catalog quantity does not change and the last unit can be sold twice.
        var code = "LAST-" + Guid.NewGuid().ToString("N")[..8];
        await Api.WithDbAsync(async db =>
        {
            db.Products.Add(Product.Create(Guid.CreateVersion7(), ProductCode.Create(code), "Last unit", 10m, stockQuantity: 1));
            await db.SaveChangesAsync(Ct);
        });
        var customer = NewCustomerId();
        var client = await Api.ClientForCustomerAsync(customer);
        var body = new { customerId = customer, items = new[] { new { productId = code, quantity = 1 } } };

        (await PostOrderAsync(client, body)).StatusCode.ShouldBe(HttpStatusCode.Created);
        (await PostOrderAsync(client, body)).StatusCode.ShouldBe(HttpStatusCode.Created);
        (await Api.WithDbAsync(db => db.Products.Where(p => p.Code == ProductCode.Create(code)).Select(p => p.StockQuantity).SingleAsync(Ct)))
            .ShouldBe(1);
    }

    [Fact(DisplayName = "Creating an order for another customer returns 403")]
    public async Task CreateOrder_ForAnotherCustomer_IsForbidden()
    {
        var client = await Api.ClientForCustomerAsync(NewCustomerId());

        var response = await PostOrderAsync(client, ExampleBody(NewCustomerId()));

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await ReadJsonAsync(response))["code"]!.GetValue<string>().ShouldBe("order.customer_mismatch");
    }

    [Fact(DisplayName = "An administrator can create an order for any customer")]
    public async Task CreateOrder_AsAdministrator_ForAnyCustomer_IsAllowed()
    {
        var admin = await Api.ClientForAdminAsync();

        (await PostOrderAsync(admin, ExampleBody(NewCustomerId()))).StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact(DisplayName = "Listing products returns the seeded catalog")]
    public async Task ListProducts_ReturnsTheSeededCatalog()
    {
        var client = await Api.ClientForCustomerAsync(NewCustomerId());

        var raw = await client.GetStringAsync("/api/products", Ct);

        raw.ShouldContain("{\"id\":\"PROD-001\",\"name\":\"Wireless Mouse\",\"unitPrice\":50.00,\"stockQuantity\":100,\"isActive\":true}");
    }
}
