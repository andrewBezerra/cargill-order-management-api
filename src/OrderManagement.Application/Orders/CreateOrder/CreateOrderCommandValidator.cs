using FluentValidation;
using OrderManagement.Application.Abstractions.Persistence;
using OrderManagement.Domain.Common;
using OrderManagement.Domain.Orders;

namespace OrderManagement.Application.Orders.CreateOrder;

/// <summary>Input rules of order creation. The aggregate enforces the same invariants again as a safety net.</summary>
public sealed class CreateOrderCommandValidator : AbstractValidator<CreateOrderCommand>
{
    public CreateOrderCommandValidator()
    {
        RuleFor(command => command.CustomerId)
            .Cascade(CascadeMode.Stop)
            .Must(Identifier.IsValid)
            .WithMessage($"customerId must be 1 to {Identifier.MaxLength} letters, digits, '-' or '_'.");

        RuleFor(command => command.Items)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .WithMessage("An order must contain at least one item.")
            .Must(items => items.All(item => item is not null))
            .WithMessage("Items cannot be null.")
            .Must(items => items.Count <= Order.MaxItems)
            .WithMessage($"An order cannot contain more than {Order.MaxItems} items.")
            .Must(items => items.Select(item => item.ProductId).Distinct(StringComparer.Ordinal).Count() == items.Count)
            .WithMessage("Each product can appear only once per order; combine the quantities in one item.");

        RuleForEach(command => command.Items).ChildRules(item =>
        {
            item.RuleFor(line => line.ProductId)
                .Must(Identifier.IsValid)
                .WithMessage($"productId must be 1 to {Identifier.MaxLength} letters, digits, '-' or '_'.");
            item.RuleFor(line => line.Quantity)
                .InclusiveBetween(OrderItem.MinQuantity, OrderItem.MaxQuantity)
                .WithMessage($"quantity must be between {OrderItem.MinQuantity} and {OrderItem.MaxQuantity}.");
        });

        RuleFor(command => command.IdempotencyKey)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .MaximumLength(IdempotencyRecord.MaxKeyLength)
            .Must(key => key.All(c => c is >= '!' and <= '~'))
            .WithName("Idempotency-Key")
            .WithMessage($"Idempotency-Key must be 1 to {IdempotencyRecord.MaxKeyLength} visible ASCII characters (a UUID is recommended).");
    }
}
