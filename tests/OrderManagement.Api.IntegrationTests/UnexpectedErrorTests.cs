using System.Net;
using Microsoft.Extensions.DependencyInjection;
using OrderManagement.Api.IntegrationTests.Infrastructure;
using OrderManagement.Application.Abstractions.Persistence;
using OrderManagement.Application.Products;

namespace OrderManagement.Api.IntegrationTests;

/// <summary>"Do not expose internal exceptions or sensitive details to API consumers."</summary>
[Trait("Type", "IntegrationTests")]
public sealed class UnexpectedErrorTests(PostgresContainer postgres) : ApiTestBase(postgres)
{
    private const string Secret = "Host=db-internal;Password=hunter2";

    protected override Action<IServiceCollection>? ConfigureServices =>
        services => services.AddScoped<IProductReadStore, ExplodingProductReadStore>();

    [Fact(DisplayName = "An unexpected exception returns a generic 500 with a traceId and no details")]
    public async Task AnUnexpectedException_BecomesAGeneric500_WithATraceIdAndNoDetails()
    {
        var client = await Api.ClientForCustomerAsync(NewCustomerId());

        var response = await client.GetAsync("/api/products", Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/problem+json");
        var raw = await response.Content.ReadAsStringAsync(Ct);
        raw.ShouldContain("\"code\":\"server.error\"");
        raw.ShouldContain("traceId");
        raw.ShouldNotContain("hunter2");
        raw.ShouldNotContain(nameof(InvalidOperationException));
        raw.ShouldNotContain(nameof(ExplodingProductReadStore));
    }

    private sealed class ExplodingProductReadStore : IProductReadStore
    {
        public Task<IReadOnlyList<ProductResponse>> ListAsync(CancellationToken cancellationToken) =>
            throw new InvalidOperationException($"Could not connect: {Secret}");
    }
}
