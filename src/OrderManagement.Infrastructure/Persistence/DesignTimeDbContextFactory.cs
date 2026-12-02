using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace OrderManagement.Infrastructure.Persistence;

/// <summary>
/// Used only by <c>dotnet ef</c> to build migrations. Creating a migration needs no database; applying one reads
/// the connection string from <c>ConnectionStrings__OrderManagement</c>.
/// </summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<OrderManagementDbContext>
{
    public OrderManagementDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__OrderManagement")
            ?? "Host=localhost;Database=order_management";
        var options = new DbContextOptionsBuilder<OrderManagementDbContext>();
        InfrastructureServiceCollectionExtensions.ConfigureDbContext(options, connectionString, new DatabaseOptions().MaxRetryCount);
        return new OrderManagementDbContext(options.Options);
    }
}
