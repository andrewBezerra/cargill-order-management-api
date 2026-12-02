using System.Diagnostics;
using Microsoft.Extensions.Logging;
using OrderManagement.Application.Abstractions.Messaging;
using OrderManagement.Domain.Common;

namespace OrderManagement.Application.Abstractions.Behaviors;

/// <summary>Logs every command with its outcome and duration. Request bodies are not logged.</summary>
public sealed class LoggingCommandHandler<TCommand, TResponse>(
    ICommandHandler<TCommand, TResponse> inner,
    ILogger<LoggingCommandHandler<TCommand, TResponse>> logger) : ICommandHandler<TCommand, TResponse>
    where TCommand : ICommand<TResponse>
{
    public async Task<Result<TResponse>> HandleAsync(TCommand command, CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        var result = await inner.HandleAsync(command, cancellationToken);
        RequestLog.Completed(logger, typeof(TCommand).Name, result, Stopwatch.GetElapsedTime(started));
        return result;
    }
}

/// <summary>Logs every query with its outcome and duration.</summary>
public sealed class LoggingQueryHandler<TQuery, TResponse>(
    IQueryHandler<TQuery, TResponse> inner,
    ILogger<LoggingQueryHandler<TQuery, TResponse>> logger) : IQueryHandler<TQuery, TResponse>
    where TQuery : IQuery<TResponse>
{
    public async Task<Result<TResponse>> HandleAsync(TQuery query, CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        var result = await inner.HandleAsync(query, cancellationToken);
        RequestLog.Completed(logger, typeof(TQuery).Name, result, Stopwatch.GetElapsedTime(started));
        return result;
    }
}

internal static partial class RequestLog
{
    public static void Completed(ILogger logger, string request, Result result, TimeSpan elapsed)
    {
        if (result.IsSuccess)
        {
            Succeeded(logger, request, elapsed.TotalMilliseconds);
        }
        else
        {
            Failed(logger, request, result.Error.Code, elapsed.TotalMilliseconds);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "{Request} succeeded in {ElapsedMs:0.0} ms")]
    private static partial void Succeeded(ILogger logger, string request, double elapsedMs);

    [LoggerMessage(Level = LogLevel.Information, Message = "{Request} failed with {ErrorCode} in {ElapsedMs:0.0} ms")]
    private static partial void Failed(ILogger logger, string request, string errorCode, double elapsedMs);
}
