using FluentValidation;
using OrderManagement.Application.Abstractions.Messaging;
using OrderManagement.Application.Abstractions.Persistence;
using OrderManagement.Application.Abstractions.Security;
using OrderManagement.Domain.Common;
using OrderManagement.Domain.Customers;

namespace OrderManagement.Application.Orders.ListOrders;

/// <summary>Lists a customer's orders, newest first, one page at a time.</summary>
public sealed record ListOrdersQuery(string CustomerId, int Page, int PageSize) : IQuery<PagedResponse<OrderResponse>>
{
    public const int DefaultPage = 1;
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;
}

public sealed class ListOrdersQueryValidator : AbstractValidator<ListOrdersQuery>
{
    public ListOrdersQueryValidator()
    {
        RuleFor(query => query.CustomerId)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .WithMessage("customerId is required.")
            .Must(Identifier.IsValid)
            .WithMessage($"customerId must be 1 to {Identifier.MaxLength} letters, digits, '-' or '_'.");

        RuleFor(query => query.Page)
            .GreaterThanOrEqualTo(1)
            .WithMessage("page starts at 1.");

        RuleFor(query => query.PageSize)
            .InclusiveBetween(1, ListOrdersQuery.MaxPageSize)
            .WithMessage($"pageSize must be between 1 and {ListOrdersQuery.MaxPageSize}.");
    }
}

public sealed class ListOrdersQueryHandler(IUserContext user, IOrderReadStore readStore)
    : IQueryHandler<ListOrdersQuery, PagedResponse<OrderResponse>>
{
    /// <summary>
    /// Asking for another customer's list is 403, unlike reading another customer's order (404): the customer id
    /// is in the request already, so there is no existence to hide.
    /// </summary>
    public async Task<Result<PagedResponse<OrderResponse>>> HandleAsync(ListOrdersQuery query, CancellationToken cancellationToken)
    {
        var customerId = CustomerId.Create(query.CustomerId);
        if (!user.CanAccess(customerId))
        {
            return OrderApplicationErrors.ListForbidden;
        }

        return await readStore.ListByCustomerAsync(customerId, query.Page, query.PageSize, cancellationToken);
    }
}
