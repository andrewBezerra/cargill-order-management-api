using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace OrderManagement.Api.IntegrationTests.Infrastructure;

/// <summary>One database and one API per test class. Tests use their own customer ids, so they never collide.</summary>
public abstract class ApiTestBase(PostgresContainer postgres) : IAsyncLifetime
{
    protected ApiFactory Api { get; private set; } = null!;

    protected virtual bool StubExternalTransports => true;

    /// <summary>Configuration overrides for this class's API, on top of the test defaults.</summary>
    protected virtual IReadOnlyDictionary<string, string>? Settings => null;

    /// <summary>Service replacements for this class's API.</summary>
    protected virtual Action<Microsoft.Extensions.DependencyInjection.IServiceCollection>? ConfigureServices => null;

    public async ValueTask InitializeAsync()
    {
        Api = new ApiFactory(await postgres.CreateDatabaseAsync(), StubExternalTransports, Settings, ConfigureServices);
        _ = Api.Server; // starts the host, which applies the migrations
    }

    public virtual async ValueTask DisposeAsync()
    {
        await Api.DisposeAsync();
        GC.SuppressFinalize(this);
    }

    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    protected static string NewCustomerId() => "CUST-" + Guid.NewGuid().ToString("N")[..12];

    protected static object ExampleBody(string customerId) => new
    {
        customerId,
        items = new[]
        {
            new { productId = "PROD-001", quantity = 2 },
            new { productId = "PROD-002", quantity = 1 },
        },
    };

    protected static Task<HttpResponseMessage> PostOrderAsync(HttpClient client, object body, string? idempotencyKey = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/orders") { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", idempotencyKey ?? Guid.NewGuid().ToString());
        return client.SendAsync(request, Ct);
    }

    protected static async Task<JsonObject> ReadJsonAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonObject>(Ct))!;

    protected static async Task<string> PlaceExampleOrderAsync(HttpClient client, string customerId)
    {
        var response = await PostOrderAsync(client, ExampleBody(customerId));
        response.EnsureSuccessStatusCode();
        return (await ReadJsonAsync(response))["id"]!.GetValue<string>();
    }
}
