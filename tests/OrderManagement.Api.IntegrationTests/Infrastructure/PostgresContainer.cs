using Npgsql;
using Testcontainers.PostgreSql;

[assembly: AssemblyFixture(typeof(OrderManagement.Api.IntegrationTests.Infrastructure.PostgresContainer))]

namespace OrderManagement.Api.IntegrationTests.Infrastructure;

/// <summary>
/// One disposable PostgreSQL 16 server for the whole test run (the same major version as the shared server).
/// Each test class gets its own database, so classes run in parallel without seeing each other's data.
/// </summary>
public sealed class PostgresContainer : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:16").Build();

    public async ValueTask InitializeAsync() => await _container.StartAsync();

    public async ValueTask DisposeAsync() => await _container.DisposeAsync();

    /// <summary>Creates an empty database and returns its connection string.</summary>
    public async Task<string> CreateDatabaseAsync()
    {
        var name = "test_" + Guid.NewGuid().ToString("N");
        await using (var connection = new NpgsqlConnection(_container.GetConnectionString()))
        {
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand($"CREATE DATABASE {name}", connection);
            await command.ExecuteNonQueryAsync();
        }

        return new NpgsqlConnectionStringBuilder(_container.GetConnectionString()) { Database = name }.ConnectionString;
    }
}
