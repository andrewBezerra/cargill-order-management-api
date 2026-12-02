using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using OrderManagement.Api.ErrorHandling;
using OrderManagement.Api.Security;
using OrderManagement.Application.Abstractions.Messaging;
using OrderManagement.Application.Orders;
using OrderManagement.Application.Orders.CancelOrder;
using OrderManagement.Application.Orders.CreateOrder;
using OrderManagement.Application.Orders.GetOrder;
using OrderManagement.Application.Orders.ListOrders;
using OrderManagement.Domain.Common;

namespace OrderManagement.Api.Endpoints;

/// <summary>
/// The four endpoints of the brief. They only translate HTTP to a use case and the result back to HTTP; every
/// rule lives in the application and domain layers.
/// </summary>
public static class OrderEndpoints
{
    public const string IdempotencyKeyHeader = "Idempotency-Key";
    public const string IdempotentReplayedHeader = "Idempotent-Replayed";

    public static IEndpointRouteBuilder MapOrderEndpoints(this IEndpointRouteBuilder app)
    {
        var orders = app.MapGroup("/api/orders").WithTags("Orders");

        orders.MapPost("/", CreateAsync)
            .RequireRateLimiting(RateLimiting.WritePolicy)
            .WithName("CreateOrder")
            .WithSummary("Create an order")
            .WithDescription(
                "Places an order with one or more products. Prices and totals are calculated by the server from the catalog, " +
                "and stock is checked before the order is created. The Idempotency-Key header is required: repeating a request " +
                "with the same key and body returns the original order (with Idempotent-Replayed: true) instead of creating another.")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        orders.MapGet("/{id}", GetAsync)
            .RequireRateLimiting(RateLimiting.ReadPolicy)
            .WithName("GetOrder")
            .WithSummary("Retrieve an order")
            .WithDescription("Returns the order with the given number (for example ORD-10001). Another customer's order is reported as not found.")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        orders.MapGet("/", ListAsync)
            .RequireRateLimiting(RateLimiting.ReadPolicy)
            .WithName("ListOrders")
            .WithSummary("List customer orders with pagination")
            .WithDescription("Lists a customer's orders, newest first. page starts at 1; pageSize defaults to 20 and is at most 100.")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        orders.MapPost("/{id}/cancel", CancelAsync)
            .RequireRateLimiting(RateLimiting.WritePolicy)
            .WithName("CancelOrder")
            .WithSummary("Cancel an order")
            .WithDescription(
                "Cancels a Pending or Confirmed order. Shipped and Delivered orders can no longer be cancelled (409). " +
                "Cancelling an order that is already cancelled succeeds and returns it unchanged.")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        return app;
    }

    internal static async Task<Results<Created<OrderResponse>, ProblemHttpResult>> CreateAsync(
        CreateOrderRequest request,
        [FromHeader(Name = IdempotencyKeyHeader)] string? idempotencyKey,
        ICommandDispatcher dispatcher,
        HttpResponse response,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey))
        {
            return Error.Validation(new Dictionary<string, string[]>
            {
                [IdempotencyKeyHeader] = [$"The {IdempotencyKeyHeader} header is required. Send a new unique value (a UUID) per order."],
            }).ToProblem();
        }

        var command = new CreateOrderCommand(
            request.CustomerId ?? string.Empty,
            [.. (request.Items ?? []).Select(item => item is null ? null! : new CreateOrderItem(item.ProductId ?? string.Empty, item.Quantity))],
            idempotencyKey);

        var result = await dispatcher.DispatchAsync<CreateOrderCommand, CreateOrderResult>(command, cancellationToken);
        if (!result.IsSuccess)
        {
            return result.Error.ToProblem();
        }

        if (result.Value.Replayed)
        {
            response.Headers[IdempotentReplayedHeader] = "true";
        }

        var order = result.Value.Order;
        return TypedResults.Created($"/api/orders/{order.Id}", order);
    }

    internal static async Task<Results<Ok<OrderResponse>, ProblemHttpResult>> GetAsync(
        string id,
        IQueryHandler<GetOrderQuery, OrderResponse> handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new GetOrderQuery(id), cancellationToken);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.Error.ToProblem();
    }

    internal static async Task<Results<Ok<PagedResponse<OrderResponse>>, ProblemHttpResult>> ListAsync(
        string? customerId,
        int? page,
        int? pageSize,
        IQueryHandler<ListOrdersQuery, PagedResponse<OrderResponse>> handler,
        CancellationToken cancellationToken)
    {
        var query = new ListOrdersQuery(
            customerId ?? string.Empty,
            page ?? ListOrdersQuery.DefaultPage,
            pageSize ?? ListOrdersQuery.DefaultPageSize);
        var result = await handler.HandleAsync(query, cancellationToken);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.Error.ToProblem();
    }

    internal static async Task<Results<Ok<OrderResponse>, ProblemHttpResult>> CancelAsync(
        string id,
        ICommandDispatcher dispatcher,
        CancellationToken cancellationToken)
    {
        var result = await dispatcher.DispatchAsync<CancelOrderCommand, OrderResponse>(new CancelOrderCommand(id), cancellationToken);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.Error.ToProblem();
    }
}

/// <summary>Create-order body, exactly as in the brief. There is no price field: the server prices the order.</summary>
/// <param name="CustomerId">Customer placing the order, such as <c>CUST-1001</c>. Must match the token's customer.</param>
/// <param name="Items">One or more products, each at most once.</param>
public sealed record CreateOrderRequest(string? CustomerId, IReadOnlyList<CreateOrderItemRequest?>? Items);

/// <param name="ProductId">Product code, such as <c>PROD-001</c>.</param>
/// <param name="Quantity">Units, from 1 to 1000.</param>
public sealed record CreateOrderItemRequest(string? ProductId, int Quantity);
