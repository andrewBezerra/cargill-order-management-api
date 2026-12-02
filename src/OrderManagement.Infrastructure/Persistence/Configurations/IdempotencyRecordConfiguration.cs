using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OrderManagement.Application.Abstractions.Persistence;
using OrderManagement.Application.Orders;
using OrderManagement.Domain.Common;

namespace OrderManagement.Infrastructure.Persistence.Configurations;

internal sealed class IdempotencyRecordConfiguration : IEntityTypeConfiguration<IdempotencyRecord>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public void Configure(EntityTypeBuilder<IdempotencyRecord> builder)
    {
        builder.ToTable("idempotency_keys");

        // The key is scoped by customer: two customers may pick the same value independently.
        builder.HasKey(record => new { record.CustomerId, record.Key }).HasName(IdempotencyRecord.KeyConstraintName);

        builder.Property(record => record.CustomerId).HasConversion(Converters.CustomerId).HasMaxLength(Identifier.MaxLength);
        builder.Property(record => record.Key).HasMaxLength(IdempotencyRecord.MaxKeyLength);
        builder.Property(record => record.RequestHash).HasMaxLength(64).IsFixedLength();

        // The stored response is replayed verbatim, so it is kept as the JSON document it was.
        builder.Property(record => record.Response)
            .HasColumnType("jsonb")
            .HasConversion(
                response => JsonSerializer.Serialize(response, JsonOptions),
                json => JsonSerializer.Deserialize<OrderResponse>(json, JsonOptions)!);

        // Serves the periodic cleanup of expired keys.
        builder.HasIndex(record => record.ExpiresAt);
    }
}
