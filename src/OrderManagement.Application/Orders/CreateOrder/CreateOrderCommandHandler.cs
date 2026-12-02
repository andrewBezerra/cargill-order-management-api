using OrderManagement.Application.Abstractions.Messaging;
using OrderManagement.Application.Abstractions.Persistence;
using OrderManagement.Application.Abstractions.Security;
using OrderManagement.Domain.Common;
using OrderManagement.Domain.Customers;
using OrderManagement.Domain.Orders;
using OrderManagement.Domain.Products;

namespace OrderManagement.Application.Orders.CreateOrder;

/// <summary>
/// Places an order: checks ownership and idempotency, prices the items from the catalog, checks stock, and
/// writes the order, the idempotency record and the <c>OrderPlaced</c> message in one save.
/// </summary>
public sealed class CreateOrderCommandHandler(
    IUserContext user,
    IIdempotencyStore idempotency,
    IProductRepository products,
    IOrderNumberGenerator orderNumbers,
    IOrderRepository orders,
    IUnitOfWork unitOfWork,
    IdempotencyOptions idempotencyOptions,
    TimeProvider clock) : ICommandHandler<CreateOrderCommand, CreateOrderResult>
{
    public async Task<Result<CreateOrderResult>> HandleAsync(CreateOrderCommand command, CancellationToken cancellationToken)
    {
        var customerId = CustomerId.Create(command.CustomerId);
        if (!user.CanAccess(customerId))
        {
            return OrderApplicationErrors.CustomerMismatch;
        }

        var now = clock.GetUtcNow();
        var requestHash = RequestHash.Compute(command);
        var previous = await idempotency.FindAsync(customerId, command.IdempotencyKey, cancellationToken);
        if (previous is not null && !previous.IsExpired(now))
        {
            return RequestHash.Matches(previous.RequestHash, requestHash)
                ? new CreateOrderResult(previous.Response, Replayed: true)
                : OrderApplicationErrors.IdempotencyKeyReused;
        }

        var priced = await PriceAsync(command.Items, cancellationToken);
        if (!priced.IsSuccess)
        {
            return priced.Error;
        }

        var number = await orderNumbers.NextAsync(cancellationToken);
        var order = Order.Place(number, customerId, priced.Value, now);
        orders.Add(order);

        var response = OrderResponse.From(order);
        if (previous is null)
        {
            idempotency.Add(IdempotencyRecord.Create(customerId, command.IdempotencyKey, requestHash, response, now, idempotencyOptions.KeyLifetime));
        }
        else
        {
            previous.Renew(requestHash, response, now, idempotencyOptions.KeyLifetime);
        }

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (UniqueConstraintViolationException e) when (e.ConstraintName == IdempotencyRecord.KeyConstraintName)
        {
            return OrderApplicationErrors.IdempotencyConcurrentRequest;
        }

        return new CreateOrderResult(response, Replayed: false);
    }

    /// <summary>
    /// Looks every product up once and builds the priced lines. All problems of one kind are reported together,
    /// so the consumer can fix the request in one go.
    /// </summary>
    private async Task<Result<IReadOnlyCollection<OrderLine>>> PriceAsync(IReadOnlyList<CreateOrderItem> items, CancellationToken cancellationToken)
    {
        var codes = items.Select(item => ProductCode.Create(item.ProductId)).ToList();
        var catalog = (await products.GetByCodesAsync(codes, cancellationToken)).ToDictionary(product => product.Code);

        var missing = codes.Where(code => !catalog.ContainsKey(code)).Select(code => code.Value).ToList();
        if (missing.Count > 0)
        {
            return OrderApplicationErrors.ProductsNotFound(missing);
        }

        var inactive = codes.Where(code => !catalog[code].IsActive).Select(code => code.Value).ToList();
        if (inactive.Count > 0)
        {
            return OrderApplicationErrors.ProductsUnavailable(inactive);
        }

        var insufficient = items
            .Where(item => !catalog[ProductCode.Create(item.ProductId)].HasStockFor(item.Quantity))
            .Select(item => item.ProductId)
            .ToList();
        if (insufficient.Count > 0)
        {
            return OrderApplicationErrors.InsufficientStock(insufficient);
        }

        return items
            .Select(item =>
            {
                var product = catalog[ProductCode.Create(item.ProductId)];
                return new OrderLine(product.Code, item.Quantity, product.UnitPrice);
            })
            .ToList();
    }
}
