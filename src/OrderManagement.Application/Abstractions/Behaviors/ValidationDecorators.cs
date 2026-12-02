using FluentValidation;
using OrderManagement.Application.Abstractions.Messaging;
using OrderManagement.Domain.Common;

namespace OrderManagement.Application.Abstractions.Behaviors;

/// <summary>Rejects an invalid command before the handler runs, with per-field messages.</summary>
public sealed class ValidationCommandHandler<TCommand, TResponse>(
    ICommandHandler<TCommand, TResponse> inner,
    IEnumerable<IValidator<TCommand>> validators) : ICommandHandler<TCommand, TResponse>
    where TCommand : ICommand<TResponse>
{
    public async Task<Result<TResponse>> HandleAsync(TCommand command, CancellationToken cancellationToken)
    {
        var error = await Validation.ValidateAsync(command, validators, cancellationToken);
        return error is null
            ? await inner.HandleAsync(command, cancellationToken)
            : Result.Failure<TResponse>(error);
    }
}

/// <summary>Rejects an invalid query before the handler runs, with per-field messages.</summary>
public sealed class ValidationQueryHandler<TQuery, TResponse>(
    IQueryHandler<TQuery, TResponse> inner,
    IEnumerable<IValidator<TQuery>> validators) : IQueryHandler<TQuery, TResponse>
    where TQuery : IQuery<TResponse>
{
    public async Task<Result<TResponse>> HandleAsync(TQuery query, CancellationToken cancellationToken)
    {
        var error = await Validation.ValidateAsync(query, validators, cancellationToken);
        return error is null
            ? await inner.HandleAsync(query, cancellationToken)
            : Result.Failure<TResponse>(error);
    }
}

internal static class Validation
{
    public static async Task<Error?> ValidateAsync<T>(T request, IEnumerable<IValidator<T>> validators, CancellationToken cancellationToken)
    {
        var failures = new List<FluentValidation.Results.ValidationFailure>();
        foreach (var validator in validators)
        {
            var result = await validator.ValidateAsync(request, cancellationToken);
            failures.AddRange(result.Errors);
        }

        if (failures.Count == 0)
        {
            return null;
        }

        var fields = failures
            .GroupBy(failure => failure.PropertyName, StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group => group.Select(failure => failure.ErrorMessage).Distinct(StringComparer.Ordinal).ToArray(),
                StringComparer.Ordinal);
        return Error.Validation(fields);
    }
}
