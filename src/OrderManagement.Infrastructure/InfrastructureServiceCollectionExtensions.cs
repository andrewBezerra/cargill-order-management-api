using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrderManagement.Application.Abstractions.Persistence;
using OrderManagement.Infrastructure.Persistence;
using Wolverine.EntityFrameworkCore;

namespace OrderManagement.Infrastructure;

public static class InfrastructureServiceCollectionExtensions
{
    public const string ConnectionStringName = "OrderManagement";

    /// <summary>
    /// Registers persistence and its settings. <paramref name="envelopeSchema"/> is the Wolverine schema of the
    /// calling host, so the outbox rows land in that host's envelope tables. Invalid settings stop the host at startup.
    /// </summary>
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration,
        string connectionString,
        string envelopeSchema)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var database = configuration.GetSection(DatabaseOptions.Section).Get<DatabaseOptions>() ?? new DatabaseOptions();
        if (database.MaxRetryCount < 0)
        {
            throw new InvalidOperationException($"{DatabaseOptions.Section}:{nameof(DatabaseOptions.MaxRetryCount)} cannot be negative.");
        }

        services.AddOptions<IdempotencyOptions>()
            .Bind(configuration.GetSection(IdempotencyOptions.Section))
            .Validate(options => options.IsValid(), $"{IdempotencyOptions.Section}: KeyLifetime and CleanupInterval must be positive.")
            .ValidateOnStart();
        services.AddSingleton(provider => provider.GetRequiredService<IOptions<IdempotencyOptions>>().Value);

        services.AddDbContextWithWolverineIntegration<OrderManagementDbContext>(
            options => ConfigureDbContext(options, connectionString, database.MaxRetryCount),
            envelopeSchema);

        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IOrderRepository, OrderRepository>();
        services.AddScoped<IProductRepository, ProductRepository>();
        services.AddScoped<IOrderNumberGenerator, OrderNumberGenerator>();
        services.AddScoped<IIdempotencyStore, IdempotencyStore>();
        services.AddScoped<IOrderReadStore, OrderReadStore>();
        services.AddScoped<IProductReadStore, ProductReadStore>();

        // A cheap query over the pooled connection, rather than the default CanConnectAsync probe, so a readiness
        // call costs one round trip on an existing connection and never opens a new one.
        services.AddHealthChecks().AddDbContextCheck<OrderManagementDbContext>(
            "database",
            tags: ["ready"],
            customTestQuery: async (db, cancellationToken) =>
                await db.Database.SqlQuery<int>($"SELECT 1 AS \"Value\"").SingleAsync(cancellationToken) == 1);
        return services;
    }

    internal static DbContextOptionsBuilder ConfigureDbContext(DbContextOptionsBuilder options, string connectionString, int maxRetryCount) =>
        options
            .UseNpgsql(connectionString, npgsql =>
            {
                // Retries transient failures (dropped connections, failovers). Safe here because every command
                // is a single SaveChanges, with no user-initiated transaction to replay.
                npgsql.EnableRetryOnFailure(maxRetryCount);
                npgsql.MigrationsHistoryTable("__ef_migrations_history", OrderManagementDbContext.Schema);
            })
            .UseSnakeCaseNamingConvention();
}
