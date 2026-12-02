using System.Diagnostics;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace OrderManagement.Api.ErrorHandling;

/// <summary>
/// Last line of defence. Unexpected exceptions become a generic 500 with only a trace id; the exception itself is
/// logged, never returned. Malformed requests (bad JSON, wrong types) become a 400 without the parser's message.
/// </summary>
internal sealed partial class GlobalExceptionHandler(IProblemDetailsService problemDetails, ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        var (status, code, detail) = exception switch
        {
            BadHttpRequestException bad => (bad.StatusCode, "request.malformed", "The request body or parameters could not be read."),
            _ => (StatusCodes.Status500InternalServerError, "server.error", "The server could not complete the request."),
        };

        var request = httpContext.Request;
        if (status >= StatusCodes.Status500InternalServerError)
        {
            if (logger.IsEnabled(LogLevel.Error))
            {
                LogUnhandled(logger, exception, request.Method, request.Path.Value ?? string.Empty, Activity.Current?.TraceId.ToString());
            }
        }
        else if (logger.IsEnabled(LogLevel.Information))
        {
            var exceptionType = exception.GetType().Name;
            LogRejected(logger, request.Method, request.Path.Value ?? string.Empty, exceptionType);
        }

        httpContext.Response.StatusCode = status;
        var problem = new ProblemDetails { Status = status, Title = ProblemMapping.TitleFor(status), Detail = detail };
        problem.Extensions[ProblemMapping.CodeExtension] = code;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problem,
            Exception = exception,
        });
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Unhandled exception on {Method} {Path} (trace {TraceId})")]
    private static partial void LogUnhandled(ILogger logger, Exception exception, string method, string path, string? traceId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Rejected malformed request {Method} {Path}: {ExceptionType}")]
    private static partial void LogRejected(ILogger logger, string method, string path, string exceptionType);
}
