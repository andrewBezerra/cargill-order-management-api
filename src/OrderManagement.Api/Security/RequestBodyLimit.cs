using Microsoft.AspNetCore.Mvc;
using OrderManagement.Api.ErrorHandling;

namespace OrderManagement.Api.Security;

/// <summary>Request size limits, bound from the <c>RequestLimits</c> configuration section.</summary>
public sealed class RequestLimitsOptions
{
    public const string Section = "RequestLimits";

    /// <summary>100 KB, the default of Azure API Management's JSON validation policy.</summary>
    public const long DefaultMaxBodyBytes = 100 * 1024;

    /// <summary>
    /// Largest request body accepted. The largest valid order (50 items, 50-character ids) is about 4 KB of compact
    /// JSON and about 19 KB indented with every character escaped, so the default leaves ample room for legitimate
    /// requests while refusing oversized ones before they are read.
    /// </summary>
    public long MaxBodyBytes { get; set; } = DefaultMaxBodyBytes;
}

/// <summary>
/// Rejects request bodies above the configured limit before they are read. Kestrel enforces the same limit for
/// streamed (chunked) bodies; this check answers declared sizes early, with a problem response, on any server.
/// </summary>
public static class RequestBodyLimit
{
    public static RequestLimitsOptions ReadRequestLimits(this IConfiguration configuration)
    {
        var options = configuration.GetSection(RequestLimitsOptions.Section).Get<RequestLimitsOptions>() ?? new RequestLimitsOptions();
        return options.MaxBodyBytes > 0
            ? options
            : throw new InvalidOperationException($"{RequestLimitsOptions.Section}:{nameof(RequestLimitsOptions.MaxBodyBytes)} must be positive.");
    }

    public static IApplicationBuilder UseRequestBodyLimit(this IApplicationBuilder app, RequestLimitsOptions limits)
    {
        ArgumentNullException.ThrowIfNull(limits);
        var maxBytes = limits.MaxBodyBytes;

        return app.Use(async (context, next) =>
        {
            if (context.Request.ContentLength > maxBytes)
            {
                context.Response.StatusCode = StatusCodes.Status413PayloadTooLarge;
                var problem = new ProblemDetails
                {
                    Status = StatusCodes.Status413PayloadTooLarge,
                    Title = "The request body is too large.",
                    Detail = $"Request bodies are limited to {maxBytes} bytes.",
                };
                problem.Extensions[ProblemMapping.CodeExtension] = "request.too_large";

                // TryWriteAsync, not WriteAsync: a client that accepts no JSON gets the bare 413 instead of an
                // exception (and a logged 500) from content negotiation.
                await context.RequestServices.GetRequiredService<IProblemDetailsService>()
                    .TryWriteAsync(new ProblemDetailsContext { HttpContext = context, ProblemDetails = problem });
                return;
            }

            await next(context);
        });
    }
}
