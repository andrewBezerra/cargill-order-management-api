using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using OrderManagement.Infrastructure.Persistence;
using Wolverine;

namespace OrderManagement.Api.IntegrationTests.Infrastructure;

/// <summary>
/// The real API in memory, against a real PostgreSQL database, in the Development environment (migrations on
/// startup and the dev token endpoint, as in docker compose). Rate limits are raised so tests are not throttled.
/// </summary>
public sealed class ApiFactory(
    string connectionString,
    bool stubExternalTransports = true,
    IReadOnlyDictionary<string, string>? settings = null,
    Action<IServiceCollection>? configureServices = null) : WebApplicationFactory<Program>
{
    public string ConnectionString { get; } = connectionString;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:OrderManagement", ConnectionString);
        builder.UseSetting("Database:ApplyMigrationsOnStartup", "true");
        builder.UseSetting("RateLimiting:WritesPerMinute", "100000");
        builder.UseSetting("RateLimiting:ReadsPerMinute", "100000");
        builder.UseSetting("RateLimiting:DevTokensPerMinute", "100000");
        builder.UseSetting("Serilog:MinimumLevel:Default", "Warning");
        foreach (var (key, value) in settings ?? new Dictionary<string, string>())
        {
            builder.UseSetting(key, value);
        }

        if (configureServices is not null)
        {
            builder.ConfigureServices(configureServices);
        }

        if (stubExternalTransports)
        {
            // Messages are still written to the outbox, but not sent to the queue: API tests stay independent of
            // the worker. The end-to-end test runs with the real transport.
            builder.ConfigureServices(services => services.DisableAllExternalWolverineTransports());
        }
    }

    /// <summary>A client authenticated as <paramref name="customerId"/>, with a token from the dev endpoint.</summary>
    public async Task<HttpClient> ClientForCustomerAsync(string customerId) => await ClientWithTokenAsync(new { customerId });

    public async Task<HttpClient> ClientForAdminAsync() => await ClientWithTokenAsync(new { role = "admin" });

    public async Task<T> WithDbAsync<T>(Func<OrderManagementDbContext, Task<T>> action)
    {
        await using var scope = Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<OrderManagementDbContext>());
    }

    public Task WithDbAsync(Func<OrderManagementDbContext, Task> action) =>
        WithDbAsync(async db =>
        {
            await action(db);
            return true;
        });

    private async Task<HttpClient> ClientWithTokenAsync(object request)
    {
        var client = CreateClient();
        var response = await client.PostAsJsonAsync("/api/dev/token", request);
        response.EnsureSuccessStatusCode();
        var token = (await response.Content.ReadFromJsonAsync<JsonObject>())!["accessToken"]!.GetValue<string>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }
}
