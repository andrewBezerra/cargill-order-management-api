using OrderManagement.Application.Abstractions.Messaging;
using OrderManagement.Application.Abstractions.Persistence;
using OrderManagement.Domain.Common;

namespace OrderManagement.Application.Products;

/// <summary>Lists the catalog, so a consumer can see what can be ordered. Not part of the brief's endpoints.</summary>
public sealed record ListProductsQuery : IQuery<IReadOnlyList<ProductResponse>>;

public sealed class ListProductsQueryHandler(IProductReadStore readStore) : IQueryHandler<ListProductsQuery, IReadOnlyList<ProductResponse>>
{
    public async Task<Result<IReadOnlyList<ProductResponse>>> HandleAsync(ListProductsQuery query, CancellationToken cancellationToken) =>
        Result.Success(await readStore.ListAsync(cancellationToken));
}
