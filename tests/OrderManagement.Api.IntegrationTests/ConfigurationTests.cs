using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrderManagement.Application.Abstractions.Persistence;
using OrderManagement.Infrastructure;
using OrderManagement.Worker;

namespace OrderManagement.Api.IntegrationTests;

/// <summary>Settings read from configuration: defaults, overrides and rejection of invalid values.</summary>
[Trait("Type", "UnitTests")]
public sealed class ConfigurationTests
{
    private const string AnyConnectionString = "Host=localhost;Database=unused";

    private static IConfiguration Config(params (string Key, string Value)[] values) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(values.Select(pair => new KeyValuePair<string, string?>(pair.Key, pair.Value)))
            .Build();

    private static IdempotencyOptions ResolveIdempotency(IConfiguration configuration)
    {
        var services = new ServiceCollection().AddLogging();
        services.AddInfrastructure(configuration, AnyConnectionString, "wolverine_test");
        return services.BuildServiceProvider().GetRequiredService<IOptions<IdempotencyOptions>>().Value;
    }

    [Fact(DisplayName = "Idempotency settings default to a 24-hour key lifetime and a 15-minute cleanup")]
    public void Idempotency_Defaults()
    {
        var options = ResolveIdempotency(Config());

        options.KeyLifetime.ShouldBe(TimeSpan.FromHours(24));
        options.CleanupInterval.ShouldBe(TimeSpan.FromMinutes(15));
    }

    [Fact(DisplayName = "Idempotency settings are read from configuration")]
    public void Idempotency_IsReadFromConfiguration()
    {
        var options = ResolveIdempotency(Config(("Idempotency:KeyLifetime", "02:00:00"), ("Idempotency:CleanupInterval", "00:05:00")));

        options.KeyLifetime.ShouldBe(TimeSpan.FromHours(2));
        options.CleanupInterval.ShouldBe(TimeSpan.FromMinutes(5));
    }

    [Fact(DisplayName = "A non-positive idempotency key lifetime is rejected")]
    public void Idempotency_NonPositiveLifetime_IsRejected() =>
        Should.Throw<OptionsValidationException>(() => ResolveIdempotency(Config(("Idempotency:KeyLifetime", "00:00:00"))));

    [Fact(DisplayName = "A negative database retry count is rejected")]
    public void Database_NegativeRetryCount_IsRejected() =>
        Should.Throw<InvalidOperationException>(() =>
            new ServiceCollection().AddInfrastructure(Config(("Database:MaxRetryCount", "-1")), AnyConnectionString, "wolverine_test"));

    [Fact(DisplayName = "The worker retry schedule has defaults")]
    public void MessageRetry_Defaults()
    {
        var options = new MessageRetryOptions();

        options.EffectiveCooldowns.ShouldBe([TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(500), TimeSpan.FromSeconds(2)]);
        options.EffectiveScheduled.ShouldBe([TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(1)]);
    }

    [Fact(DisplayName = "A configured retry schedule replaces the defaults instead of adding to them")]
    public void MessageRetry_ConfiguredScheduleReplacesTheDefaults()
    {
        var options = Config(("Messaging:Retry:Cooldowns:0", "00:00:01"), ("Messaging:Retry:Scheduled:0", "00:05:00"))
            .GetSection(MessageRetryOptions.Section).Get<MessageRetryOptions>()!;

        options.EffectiveCooldowns.ShouldBe([TimeSpan.FromSeconds(1)]);
        options.EffectiveScheduled.ShouldBe([TimeSpan.FromMinutes(5)]);
    }

    [Fact(DisplayName = "A non-positive retry delay is rejected")]
    public void MessageRetry_NonPositiveDelay_IsRejected()
    {
        var options = Config(("Messaging:Retry:Cooldowns:0", "00:00:00"))
            .GetSection(MessageRetryOptions.Section).Get<MessageRetryOptions>()!;

        Should.Throw<InvalidOperationException>(() => options.EffectiveCooldowns);
    }
}
