using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Mvc;
using OrderManagement.Api.ErrorHandling;

namespace OrderManagement.Api.Security;

/// <summary>Per-caller limits, bound from the <c>RateLimiting</c> configuration section.</summary>
public sealed class RateLimitingOptions
{
    public const string Section = "RateLimiting";

    /// <summary>Order creations and cancellations per caller per minute.</summary>
    public int WritesPerMinute { get; set; } = 30;

    /// <summary>Reads per caller per minute.</summary>
    public int ReadsPerMinute { get; set; } = 300;

    /// <summary>Health check calls per client address per minute (they are anonymous).</summary>
    public int HealthChecksPerMinute { get; set; } = 60;

    /// <summary>Dev tokens per client address per minute.</summary>
    public int DevTokensPerMinute { get; set; } = 10;
}

public static class RateLimiting
{
    public const string WritePolicy = "writes";
    public const string ReadPolicy = "reads";
    public const string DevTokenPolicy = "dev-token";
    public const string HealthPolicy = "health";

    public static IServiceCollection AddApiRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        var options = configuration.GetSection(RateLimitingOptions.Section).Get<RateLimitingOptions>() ?? new RateLimitingOptions();

        services.AddRateLimiter(limiter =>
        {
            limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            limiter.AddPolicy(WritePolicy, http => PerMinute(PartitionKey(http), options.WritesPerMinute));
            limiter.AddPolicy(ReadPolicy, http => PerMinute(PartitionKey(http), options.ReadsPerMinute));
            limiter.AddPolicy(DevTokenPolicy, http => PerMinute(ClientAddress(http), options.DevTokensPerMinute));
            limiter.AddPolicy(HealthPolicy, http => PerMinute(ClientAddress(http), options.HealthChecksPerMinute));
            limiter.OnRejected = async (context, cancellationToken) =>
            {
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    context.HttpContext.Response.Headers.RetryAfter = ((int)retryAfter.TotalSeconds).ToString(CultureInfo.InvariantCulture);
                }

                var problem = new ProblemDetails
                {
                    Status = StatusCodes.Status429TooManyRequests,
                    Title = ProblemMapping.TitleFor(StatusCodes.Status429TooManyRequests),
                    Detail = "The request limit for this caller was reached. Retry after the time in Retry-After.",
                };
                problem.Extensions[ProblemMapping.CodeExtension] = "request.rate_limited";
                // TryWriteAsync: a client that accepts no JSON gets the bare 429 rather than an exception.
                await context.HttpContext.RequestServices.GetRequiredService<IProblemDetailsService>()
                    .TryWriteAsync(new ProblemDetailsContext { HttpContext = context.HttpContext, ProblemDetails = problem });
            };
        });
        return services;
    }

    /// <summary>Authenticated callers are limited per identity, so customers behind one address do not share a budget.</summary>
    private static string PartitionKey(HttpContext http) =>
        http.User.Identity?.IsAuthenticated == true ? "sub:" + http.User.Identity.Name : ClientAddress(http);

    private static string ClientAddress(HttpContext http) => "ip:" + (http.Connection.RemoteIpAddress?.ToString() ?? "unknown");

    private static RateLimitPartition<string> PerMinute(string key, int permits) =>
        RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = permits,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0,
        });
}
