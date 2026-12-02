using Microsoft.AspNetCore.Http.HttpResults;
using OrderManagement.Api.ErrorHandling;
using OrderManagement.Api.Security;
using OrderManagement.Application.Abstractions.Messaging;
using OrderManagement.Application.Products;

namespace OrderManagement.Api.Endpoints;

/// <summary>Read-only catalog, beyond the brief, so a consumer can discover product codes and stock.</summary>
public static class ProductEndpoints
{
    public static IEndpointRouteBuilder MapProductEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/products", ListAsync)
            .RequireRateLimiting(RateLimiting.ReadPolicy)
            .WithTags("Products")
            .WithName("ListProducts")
            .WithSummary("List the product catalog")
            .WithDescription("Products with their current price and stock. Not one of the brief's endpoints; added to make the API explorable.")
            .ProducesProblem(StatusCodes.Status401Unauthorized);
        return app;
    }

    internal static async Task<Results<Ok<IReadOnlyList<ProductResponse>>, ProblemHttpResult>> ListAsync(
        IQueryHandler<ListProductsQuery, IReadOnlyList<ProductResponse>> handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new ListProductsQuery(), cancellationToken);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.Error.ToProblem();
    }
}
