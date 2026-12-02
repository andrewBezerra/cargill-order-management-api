using OrderManagement.Domain.Common;

namespace OrderManagement.Application.Abstractions.Messaging;

/// <summary>Entry point for running a command from the API or the worker.</summary>
public interface ICommandDispatcher
{
    Task<Result<TResponse>> DispatchAsync<TCommand, TResponse>(TCommand command, CancellationToken cancellationToken)
        where TCommand : ICommand<TResponse>;
}
