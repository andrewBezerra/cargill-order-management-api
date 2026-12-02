using Npgsql;
using OpenTelemetry;
using OpenTelemetry.Resources;
using OrderManagement.Infrastructure;
using OrderManagement.Worker;
using Serilog;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddSerilog((services, logger) => logger
    .ReadFrom.Configuration(builder.Configuration)
    .ReadFrom.Services(services)
    .Enrich.FromLogContext()
    .Enrich.WithMachineName());

var connectionString = builder.Configuration.GetConnectionString(InfrastructureServiceCollectionExtensions.ConnectionStringName)
    ?? throw new InvalidOperationException($"Connection string '{InfrastructureServiceCollectionExtensions.ConnectionStringName}' is not configured.");

builder.Services.AddOrderWorker(builder.Configuration, connectionString);

builder.Services.AddOpenTelemetry()
    .ConfigureResource(resource => resource.AddService(builder.Configuration["OTEL_SERVICE_NAME"] ?? "order-management-worker"))
    .WithTracing(tracing => tracing.AddNpgsql().AddSource("Wolverine"))
    .WithMetrics(metrics => metrics.AddMeter("Wolverine*"));
if (!string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]))
{
    builder.Services.AddOpenTelemetry().UseOtlpExporter();
}

await builder.Build().RunAsync();
