using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using OrderManagement.Application.Abstractions.Messaging;
using OrderManagement.Application.Abstractions.Persistence;
using OrderManagement.Domain.Common;

namespace OrderManagement.Application.UnitTests;

[Trait("Type", "UnitTests")]
public sealed class PipelineTests
{
    public sealed record Ping(string Value) : ICommand<string>;

    /// <summary>Throws a concurrency conflict for the first <see cref="Counter.ConflictsBeforeSuccess"/> calls.</summary>
    private sealed class FlakyHandler(Counter counter) : ICommandHandler<Ping, string>
    {
        public Task<Result<string>> HandleAsync(Ping command, CancellationToken cancellationToken)
        {
            counter.Instances.Add(this);
            if (counter.Calls++ < counter.ConflictsBeforeSuccess)
            {
                throw new ConcurrencyConflictException("row changed");
            }

            return Task.FromResult(Result.Success(command.Value));
        }
    }

    private sealed class Counter
    {
        public int Calls { get; set; }

        public int ConflictsBeforeSuccess { get; init; }

        public List<object> Instances { get; } = [];
    }

    private static (CommandDispatcher Dispatcher, Counter Counter) Build(int conflicts)
    {
        var counter = new Counter { ConflictsBeforeSuccess = conflicts };
        var services = new ServiceCollection()
            .AddSingleton(counter)
            .AddScoped<ICommandHandler<Ping, string>, FlakyHandler>()
            .BuildServiceProvider();
        return (new CommandDispatcher(services.GetRequiredService<IServiceScopeFactory>(), NullLogger<CommandDispatcher>.Instance), counter);
    }

    [Fact(DisplayName = "The dispatcher retries a concurrency conflict in a fresh scope")]
    public async Task Dispatch_RetriesAConcurrencyConflict_InAFreshScope()
    {
        var (dispatcher, counter) = Build(conflicts: 2);

        var result = await dispatcher.DispatchAsync<Ping, string>(new Ping("pong"), CancellationToken.None);

        result.Value.ShouldBe("pong");
        counter.Calls.ShouldBe(3);
        counter.Instances.Distinct().Count().ShouldBe(3, "each attempt resolves the handler from a new scope");
    }

    [Fact(DisplayName = "The dispatcher gives up after the maximum attempts with a conflict error")]
    public async Task Dispatch_GivesUpAfterTheMaximumAttempts_WithAConflictError()
    {
        var (dispatcher, counter) = Build(conflicts: int.MaxValue);

        var result = await dispatcher.DispatchAsync<Ping, string>(new Ping("pong"), CancellationToken.None);

        result.Error!.Code.ShouldBe("request.concurrent_update");
        counter.Calls.ShouldBe(CommandDispatcher.MaxAttempts);
    }

    [Fact(DisplayName = "Queries are validated before the handler runs")]
    public async Task AddApplication_ValidatesQueriesBeforeTheHandlerRuns()
    {
        var readStore = new InMemoryOrders();
        var services = new ServiceCollection()
            .AddLogging()
            .AddScoped<IOrderReadStore>(_ => readStore)
            .AddScoped<Abstractions.Security.IUserContext>(_ => new FakeUser("CUST-1001"))
            .AddApplication()
            .BuildServiceProvider();
        await using var scope = services.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<IQueryHandler<Orders.ListOrders.ListOrdersQuery, Orders.PagedResponse<Orders.OrderResponse>>>();

        var invalid = await handler.HandleAsync(new Orders.ListOrders.ListOrdersQuery("CUST-1001", Page: 0, PageSize: 20), CancellationToken.None);
        var valid = await handler.HandleAsync(new Orders.ListOrders.ListOrdersQuery("CUST-1001", Page: 1, PageSize: 20), CancellationToken.None);

        invalid.Error!.Fields.ShouldContainKey("Page");
        valid.IsSuccess.ShouldBeTrue();
        valid.Value.TotalPages.ShouldBe(0);
    }

    [Theory(DisplayName = "Total pages rounds up")]
    [InlineData(0, 20, 0)]
    [InlineData(20, 20, 1)]
    [InlineData(21, 20, 2)]
    [InlineData(5, 0, 0)]
    public void PagedResponse_TotalPages_RoundsUp(int totalCount, int pageSize, int expected) =>
        new Orders.PagedResponse<int>([], 1, pageSize, totalCount).TotalPages.ShouldBe(expected);

    [Fact(DisplayName = "Commands are validated before the handler runs")]
    public async Task AddApplication_ValidatesBeforeTheHandlerRuns()
    {
        var services = new ServiceCollection()
            .AddLogging()
            .AddScoped<IUnitOfWork, RecordingUnitOfWork>()
            .AddScoped<IOrderRepository, InMemoryOrders>()
            .AddScoped<IIdempotencyStore, InMemoryIdempotency>()
            .AddScoped<IProductRepository, InMemoryProducts>()
            .AddScoped<IOrderNumberGenerator, SequenceNumbers>()
            .AddSingleton(new IdempotencyOptions())
            .AddScoped<Abstractions.Security.IUserContext>(_ => new FakeUser("CUST-1001"))
            .AddApplication()
            .BuildServiceProvider();
        await using var scope = services.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<ICommandHandler<Orders.CreateOrder.CreateOrderCommand, Orders.CreateOrder.CreateOrderResult>>();

        var result = await handler.HandleAsync(new Orders.CreateOrder.CreateOrderCommand("CUST-1001", [], "key"), CancellationToken.None);

        result.Error!.Type.ShouldBe(ErrorType.Validation);
        result.Error.Fields.ShouldContainKey("Items");
        scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ShouldBeOfType<RecordingUnitOfWork>().SaveCount.ShouldBe(0);
    }
}
