using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using OrderManagement.Application.Abstractions.Behaviors;
using OrderManagement.Application.Abstractions.Messaging;

namespace OrderManagement.Application;

public static class ApplicationServiceCollectionExtensions
{
    /// <summary>
    /// Registers the use cases with their decorators. Order of execution, outermost first:
    /// logging, then validation, then the handler.
    /// </summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        var assembly = typeof(ApplicationServiceCollectionExtensions).Assembly;

        services.AddValidatorsFromAssembly(assembly, ServiceLifetime.Singleton);

        services.Scan(scan => scan
            .FromAssemblies(assembly)
            .AddClasses(classes => classes.AssignableTo(typeof(ICommandHandler<,>)), publicOnly: true)
            .AsImplementedInterfaces()
            .WithScopedLifetime()
            .AddClasses(classes => classes.AssignableTo(typeof(IQueryHandler<,>)), publicOnly: true)
            .AsImplementedInterfaces()
            .WithScopedLifetime());

        // Decorate wraps what is registered so far, so the last decoration runs first.
        services.Decorate(typeof(ICommandHandler<,>), typeof(ValidationCommandHandler<,>));
        services.Decorate(typeof(ICommandHandler<,>), typeof(LoggingCommandHandler<,>));
        services.Decorate(typeof(IQueryHandler<,>), typeof(ValidationQueryHandler<,>));
        services.Decorate(typeof(IQueryHandler<,>), typeof(LoggingQueryHandler<,>));

        services.AddSingleton<ICommandDispatcher, CommandDispatcher>();
        services.AddSingleton(TimeProvider.System);
        return services;
    }
}
