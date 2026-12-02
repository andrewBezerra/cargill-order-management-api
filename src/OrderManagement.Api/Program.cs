using System.Diagnostics;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using OrderManagement.Api.Endpoints;
using OrderManagement.Api.ErrorHandling;
using OrderManagement.Api.OpenApi;
using OrderManagement.Api.Security;
using OrderManagement.Api.Serialization;
using OrderManagement.Application;
using OrderManagement.Application.Abstractions.Security;
using OrderManagement.Infrastructure;
using OrderManagement.Infrastructure.Messaging;
using OrderManagement.Infrastructure.Persistence;
using Serilog;
using Wolverine;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSerilog((services, logger) => logger
    .ReadFrom.Configuration(builder.Configuration)
    .ReadFrom.Services(services)
    .Enrich.FromLogContext()
    .Enrich.WithMachineName());

// Request bodies are small JSON documents; anything larger is rejected before it is read.
var requestLimits = builder.Configuration.ReadRequestLimits();
builder.WebHost.ConfigureKestrel(kestrel => kestrel.Limits.MaxRequestBodySize = requestLimits.MaxBodyBytes);

var connectionString = builder.Configuration.GetConnectionString(InfrastructureServiceCollectionExtensions.ConnectionStringName)
    ?? throw new InvalidOperationException($"Connection string '{InfrastructureServiceCollectionExtensions.ConnectionStringName}' is not configured.");

builder.Services
    .AddApplication()
    .AddInfrastructure(builder.Configuration, connectionString, MessagingConfiguration.ApiEnvelopeSchema)
    .AddWolverine(options => options.ConfigureOrderMessaging(connectionString, MessagingConfiguration.ApiEnvelopeSchema));

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<IUserContext, HttpUserContext>();
builder.Services.AddJwtAuthentication(builder.Configuration, builder.Environment);
builder.Services.AddApiRateLimiting(builder.Configuration);
builder.Services.AddApiDocumentation();

builder.Services.ConfigureHttpJsonOptions(json =>
{
    // Numbers are numbers: "2" is not accepted for a quantity, and the contract documents plain numbers.
    json.SerializerOptions.NumberHandling = JsonNumberHandling.Strict;
    json.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
    json.SerializerOptions.Converters.Add(new UtcDateTimeOffsetConverter());
});
builder.Services.AddProblemDetails(problem => problem.CustomizeProblemDetails = context =>
    context.ProblemDetails.Extensions["traceId"] = Activity.Current?.TraceId.ToString() ?? context.HttpContext.TraceIdentifier);
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

builder.Services.AddOpenTelemetry()
    .ConfigureResource(resource => resource.AddService(builder.Configuration["OTEL_SERVICE_NAME"] ?? "order-management-api"))
    .WithTracing(tracing => tracing
        .AddAspNetCoreInstrumentation(aspnet => aspnet.Filter = http => !http.Request.Path.StartsWithSegments("/health", StringComparison.Ordinal))
        .AddNpgsql()
        .AddSource("Wolverine"))
    .WithMetrics(metrics => metrics
        .AddAspNetCoreInstrumentation()
        .AddMeter("Wolverine*"));
if (!string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]))
{
    builder.Services.AddOpenTelemetry().UseOtlpExporter();
}

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseSecurityHeaders();
app.UseRequestBodyLimit(requestLimits);
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

if (app.Environment.IsDevelopment())
{
    // A static page served before authentication: the token is entered in its Authorize dialog.
    app.UseSwaggerUI(swagger =>
    {
        swagger.SwaggerEndpoint("/openapi/v1.json", "Order Management API v1");
        swagger.DocumentTitle = "Order Management API";
    });
}

app.UseSerilogRequestLogging();
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();

app.MapOrderEndpoints();
app.MapProductEndpoints();
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false })
    .AllowAnonymous()
    .RequireRateLimiting(RateLimiting.HealthPolicy);
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") })
    .AllowAnonymous()
    .RequireRateLimiting(RateLimiting.HealthPolicy);

if (app.Environment.IsDevelopment())
{
    app.MapDevTokenEndpoints();
    app.MapOpenApi().AllowAnonymous();
}

// Only the API applies EF migrations (the worker waits for this API to be healthy). Outside Development the
// schema is applied by a migration bundle in the release pipeline, never at startup of several instances.
if (app.Configuration.GetValue<bool>("Database:ApplyMigrationsOnStartup"))
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<OrderManagementDbContext>().Database.MigrateAsync();
}

await app.RunAsync();

