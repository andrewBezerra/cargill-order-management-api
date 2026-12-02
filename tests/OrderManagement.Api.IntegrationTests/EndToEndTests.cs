using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OrderManagement.Api.IntegrationTests.Infrastructure;
using OrderManagement.Application.IntegrationEvents;
using OrderManagement.Domain.Orders;
using OrderManagement.Worker;
using Wolverine.Tracking;

namespace OrderManagement.Api.IntegrationTests;

/// <summary>
/// The API and the worker as two hosts sharing one database, connected by the PostgreSQL queue: the asynchronous
/// processing as it runs in docker compose.
/// </summary>
[Trait("Type", "IntegrationTests")]
public sealed class EndToEndTests(PostgresContainer postgres) : ApiTestBase(postgres)
{
    private IHost? _worker;

    protected override bool StubExternalTransports => false;

    [Fact(DisplayName = "The worker confirms a placed order through the queue")]
    public async Task APlacedOrder_IsConfirmedByTheWorker()
    {
        await StartWorkerAsync();
        var customer = NewCustomerId();
        var client = await Api.ClientForCustomerAsync(customer);

        var id = await PlaceExampleOrderAsync(client, customer);

        var status = await WaitForStatusAsync(client, id, "Confirmed", TimeSpan.FromSeconds(30));
        status.ShouldBe("Confirmed");
    }

    [Fact(DisplayName = "The same event delivered twice confirms the order once")]
    public async Task TheSameEventDeliveredTwice_ConfirmsOnce()
    {
        await StartWorkerAsync();
        var customer = NewCustomerId();
        var client = await Api.ClientForCustomerAsync(customer);
        var id = await PlaceExampleOrderAsync(client, customer);
        await WaitForStatusAsync(client, id, "Confirmed", TimeSpan.FromSeconds(30));
        var order = await Api.WithDbAsync(db => db.Orders.AsNoTracking().SingleAsync(o => o.Number == Number(id), Ct));

        // A redelivery after the inbox window: the handler must see the order is no longer Pending and skip it.
        var redelivered = new OrderPlacedIntegrationEvent(order.Id, id, customer, order.TotalAmount, order.CreatedAt);
        await _worker!.InvokeMessageAndWaitAsync(redelivered);

        var after = await Api.WithDbAsync(db => db.Orders.AsNoTracking().SingleAsync(o => o.Id == order.Id, Ct));
        after.Status.ShouldBe(OrderStatus.Confirmed);
        after.UpdatedAt.ShouldBe(order.UpdatedAt);
    }

    [Fact(DisplayName = "An order cancelled before the worker processes it stays cancelled")]
    public async Task AnOrderCancelledBeforeProcessing_StaysCancelled()
    {
        await StartWorkerAsync();
        var customer = NewCustomerId();
        var client = await Api.ClientForCustomerAsync(customer);
        var id = await PlaceExampleOrderAsync(client, customer);
        await client.PostAsync($"/api/orders/{id}/cancel", null, Ct);
        var orderId = await Api.WithDbAsync(db => db.Orders.Where(o => o.Number == Number(id)).Select(o => o.Id).SingleAsync(Ct));

        await _worker!.InvokeMessageAndWaitAsync(new OrderPlacedIntegrationEvent(orderId, id, customer, 150.00m, DateTimeOffset.UtcNow));

        (await Api.WithDbAsync(db => db.Orders.Where(o => o.Id == orderId).Select(o => o.Status).SingleAsync(Ct)))
            .ShouldBe(OrderStatus.Cancelled);
    }

    public override async ValueTask DisposeAsync()
    {
        if (_worker is not null)
        {
            await _worker.StopAsync(CancellationToken.None);
            _worker.Dispose();
        }

        await base.DisposeAsync();
    }

    private async Task StartWorkerAsync()
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = "Development" });
        builder.Services.AddOrderWorker(builder.Configuration, Api.ConnectionString);
        builder.Services.AddSingleton(TimeProvider.System);
        _worker = builder.Build();
        await _worker.StartAsync(Ct);
    }

    private static async Task<string> WaitForStatusAsync(HttpClient client, string id, string expected, TimeSpan timeout)
    {
        var deadline = DateTimeOffset.UtcNow + timeout;
        string status;
        do
        {
            var order = await client.GetFromJsonAsync<JsonObject>($"/api/orders/{id}", Ct);
            status = order!["status"]!.GetValue<string>();
            if (status == expected)
            {
                break;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250), Ct);
        }
        while (DateTimeOffset.UtcNow < deadline);

        return status;
    }

    private static OrderNumber Number(string id)
    {
        OrderNumber.TryParse(id, out var number).ShouldBeTrue();
        return number;
    }
}
