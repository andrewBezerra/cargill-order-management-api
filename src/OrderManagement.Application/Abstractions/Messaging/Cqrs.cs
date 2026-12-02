using System.Diagnostics.CodeAnalysis;
using OrderManagement.Domain.Common;

namespace OrderManagement.Application.Abstractions.Messaging;

/// <summary>A request that changes state. It is committed by a single save (see <c>IUnitOfWork</c>).</summary>
/// <typeparam name="TResponse">What the handler returns. Binds the command to its handler at compile time.</typeparam>
[SuppressMessage("Major Code Smell", "S2326:Unused type parameters should be removed", Justification = "Marker interface: the type parameter binds the request to its response type.")]
public interface ICommand<TResponse>;

/// <summary>A request that only reads. It never writes and never loads aggregates.</summary>
/// <typeparam name="TResponse">What the handler returns. Binds the query to its handler at compile time.</typeparam>
[SuppressMessage("Major Code Smell", "S2326:Unused type parameters should be removed", Justification = "Marker interface: the type parameter binds the request to its response type.")]
public interface IQuery<TResponse>;

public interface ICommandHandler<in TCommand, TResponse>
    where TCommand : ICommand<TResponse>
{
    Task<Result<TResponse>> HandleAsync(TCommand command, CancellationToken cancellationToken);
}

public interface IQueryHandler<in TQuery, TResponse>
    where TQuery : IQuery<TResponse>
{
    Task<Result<TResponse>> HandleAsync(TQuery query, CancellationToken cancellationToken);
}
