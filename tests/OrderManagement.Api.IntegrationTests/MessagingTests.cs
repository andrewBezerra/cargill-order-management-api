using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OrderManagement.Api.IntegrationTests.Infrastructure;
using OrderManagement.Application.Abstractions.Messaging;
using OrderManagement.Application.IntegrationEvents;
using OrderManagement.Application.Orders.ConfirmOrder;
using OrderManagement.Domain.Orders;
using Wolverine;
using Wolverine.Tracking;

namespace OrderManagement.Api.IntegrationTests;

/// <summary>Transactional outbox and concurrency, with the queue transport stubbed (no worker).</summary>
[Trait("Type", "IntegrationTests")]
public sealed class MessagingTests(PostgresContainer postgres) : ApiTestBase(postgres)
{
    [Fact(DisplayName = "Placing an order publishes OrderPlaced through the outbox")]
    public async Task PlacingAnOrder_PublishesOrderPlaced_ThroughTheOutbox()
    {
        var customer = NewCustomerId();
        var client = await Api.ClientForCustomerAsync(customer);
        HttpResponseMessage? response = null;

        var session = await TrackAsync(async () => response = await PostOrderAsync(client, ExampleBody(customer)));

        var id = (await ReadJsonAsync(response!))["id"]!.GetValue<string>();
        var placed = session.Sent.SingleMessage<OrderPlacedIntegrationEvent>();
        placed.OrderNumber.ShouldBe(id);
        placed.CustomerId.ShouldBe(customer);
        placed.TotalAmount.ShouldBe(150.00m);
    }

    [Fact(DisplayName = "A rejected order publishes no event")]
    public async Task ARejectedOrder_PublishesNothing()
    {
        var customer = NewCustomerId();
        var client = await Api.ClientForCustomerAsync(customer);
        var outOfStock = new { customerId = customer, items = new[] { new { productId = "PROD-004", quantity = 1 } } };

        var session = await TrackAsync(() => PostOrderAsync(client, outOfStock));

        session.Sent.MessagesOf<OrderPlacedIntegrationEvent>().ShouldBeEmpty();
    }

    [Fact(DisplayName = "A replayed request does not publish the event again")]
    public async Task AReplayedRequest_DoesNotPublishAgain()
    {
        var customer = NewCustomerId();
        var client = await Api.ClientForCustomerAsync(customer);
        var key = Guid.NewGuid().ToString();
        await PostOrderAsync(client, ExampleBody(customer), key);

        var session = await TrackAsync(() => PostOrderAsync(client, ExampleBody(customer), key));

        session.Sent.MessagesOf<OrderPlacedIntegrationEvent>().ShouldBeEmpty();
    }

    [Fact(DisplayName = "Concurrent cancellations all succeed and cancel the order once")]
    public async Task ConcurrentCancellations_AllSucceed_AndTheOrderIsCancelledOnce()
    {
        var customer = NewCustomerId();
        var client = await Api.ClientForCustomerAsync(customer);
        var id = await PlaceExampleOrderAsync(client, customer);
        HttpResponseMessage[] responses = [];

        var session = await TrackAsync(async () =>
            responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => client.PostAsync($"/api/orders/{id}/cancel", null, Ct))));

        responses.ShouldAllBe(r => r.StatusCode == HttpStatusCode.OK);
        session.Sent.MessagesOf<OrderCancelledIntegrationEvent>().Count().ShouldBe(1);
    }

    [Fact(DisplayName = "A cancellation racing the worker's confirmation always ends cancelled")]
    public async Task CancellationRacingTheConfirmation_AlwaysEndsCancelled()
    {
        // Confirmed orders are still cancellable, so whichever transaction commits first, the retried loser
        // re-reads the order and the rule decides: the customer's cancellation wins.
        var customer = NewCustomerId();
        var client = await Api.ClientForCustomerAsync(customer);
        var dispatcher = Api.Services.GetRequiredService<ICommandDispatcher>();

        for (var round = 0; round < 10; round++)
        {
            var id = await PlaceExampleOrderAsync(client, customer);
            var orderId = await Api.WithDbAsync(db => db.Orders.Where(o => o.Number == Number(id)).Select(o => o.Id).SingleAsync(Ct));

            var cancel = client.PostAsync($"/api/orders/{id}/cancel", null, Ct);
            var confirm = dispatcher.DispatchAsync<ConfirmOrderCommand, ConfirmOrderOutcome>(new ConfirmOrderCommand(orderId), Ct);
            await Task.WhenAll(cancel, confirm);

            (await cancel).StatusCode.ShouldBe(HttpStatusCode.OK);
            (await confirm).IsSuccess.ShouldBeTrue();
            (await Api.WithDbAsync(db => db.Orders.Where(o => o.Id == orderId).Select(o => o.Status).SingleAsync(Ct)))
                .ShouldBe(OrderStatus.Cancelled);
        }
    }

    private Task<ITrackedSession> TrackAsync(Func<Task> action) =>
        Api.Services.TrackActivity()
            .Timeout(TimeSpan.FromSeconds(30))
            .ExecuteAndWaitAsync((IMessageContext _) => action());

    private static OrderNumber Number(string id)
    {
        OrderNumber.TryParse(id, out var number).ShouldBeTrue();
        return number;
    }
}
