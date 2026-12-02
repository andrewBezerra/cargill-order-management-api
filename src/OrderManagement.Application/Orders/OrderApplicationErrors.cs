using OrderManagement.Domain.Common;

namespace OrderManagement.Application.Orders;

/// <summary>Expected failures of the order use cases. The codes are part of the API contract.</summary>
public static class OrderApplicationErrors
{
    /// <summary>Also returned for another customer's order, so the response does not reveal that it exists.</summary>
    public static readonly Error NotFound = Error.NotFound("order.not_found", "The order was not found.");

    public static readonly Error CustomerMismatch = Error.Forbidden(
        "order.customer_mismatch",
        "The customerId does not match the authenticated customer.");

    public static readonly Error ListForbidden = Error.Forbidden(
        "order.list_forbidden",
        "Customers can only list their own orders.");

    public static readonly Error IdempotencyKeyReused = Error.Unprocessable(
        "idempotency.key_reused",
        "This Idempotency-Key was already used with a different request body.");

    public static readonly Error IdempotencyConcurrentRequest = Error.Conflict(
        "idempotency.concurrent_request",
        "Another request with the same Idempotency-Key was processed at the same time.");

    public static Error ProductsNotFound(IEnumerable<string> codes) =>
        Error.Unprocessable("product.not_found", $"Products not found: {string.Join(", ", codes)}.");

    public static Error ProductsUnavailable(IEnumerable<string> codes) =>
        Error.Unprocessable("product.unavailable", $"Products not available for sale: {string.Join(", ", codes)}.");

    public static Error InsufficientStock(IEnumerable<string> codes) =>
        Error.Conflict("stock.insufficient", $"Insufficient stock for: {string.Join(", ", codes)}.");
}
