using Microsoft.Extensions.Logging.Abstractions;
using OrderManagement.Application.Abstractions.Messaging;
using OrderManagement.Application.IntegrationEvents;
using OrderManagement.Application.Orders.ConfirmOrder;
using OrderManagement.Domain.Common;
using OrderManagement.Worker.Handlers;

namespace OrderManagement.Api.IntegrationTests;

/// <summary>How the worker's message handler reacts to each outcome, which decides retry and dead-lettering.</summary>
[Trait("Type", "UnitTests")]
public sealed class WorkerHandlerTests
{
    private static readonly OrderPlacedIntegrationEvent Placed =
        new(Guid.CreateVersion7(), "ORD-10001", "CUST-1001", 150.00m, DateTimeOffset.UtcNow);

    private sealed class FixedDispatcher(Result<ConfirmOrderOutcome> result) : ICommandDispatcher
    {
        public Task<Result<TResponse>> DispatchAsync<TCommand, TResponse>(TCommand command, CancellationToken cancellationToken)
            where TCommand : ICommand<TResponse> =>
            Task.FromResult((Result<TResponse>)(object)result);
    }

    [Theory(DisplayName = "A confirmed or skipped outcome completes the message")]
    [InlineData(ConfirmOrderOutcome.Confirmed)]
    [InlineData(ConfirmOrderOutcome.Skipped)]
    public async Task ASuccessfulOutcome_CompletesTheMessage(ConfirmOrderOutcome outcome)
    {
        var handler = new OrderPlacedHandler(new FixedDispatcher(outcome), NullLogger<OrderPlacedHandler>.Instance);

        await Should.NotThrowAsync(() => handler.HandleAsync(Placed, TestContext.Current.CancellationToken));
    }

    [Fact(DisplayName = "The worker drops an event for a missing order instead of retrying")]
    public async Task AMissingOrder_IsDroppedRatherThanRetried()
    {
        var handler = new OrderPlacedHandler(
            new FixedDispatcher(Error.NotFound("order.not_found", "Missing.")),
            NullLogger<OrderPlacedHandler>.Instance);

        await Should.NotThrowAsync(() => handler.HandleAsync(Placed, TestContext.Current.CancellationToken));
    }

    [Fact(DisplayName = "Any other failure throws, so the worker retries or dead-letters it")]
    public async Task AnyOtherFailure_Throws_SoTheErrorPolicyRetriesOrDeadLetters()
    {
        var handler = new OrderPlacedHandler(
            new FixedDispatcher(Error.Conflict("request.concurrent_update", "Conflict.")),
            NullLogger<OrderPlacedHandler>.Instance);

        await Should.ThrowAsync<InvalidOperationException>(() => handler.HandleAsync(Placed, TestContext.Current.CancellationToken));
    }
}
