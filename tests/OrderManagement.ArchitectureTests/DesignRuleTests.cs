using System.Reflection;
using ArchUnitNET.Domain;
using ArchUnitNET.Loader;
using ArchUnitNET.xUnitV3;
using OrderManagement.Api.Endpoints;
using OrderManagement.Application.Abstractions.Messaging;
using OrderManagement.Domain.Common;
using OrderManagement.Domain.Orders;
using OrderManagement.Infrastructure.Persistence;
using OrderManagement.Worker;
using static ArchUnitNET.Fluent.ArchRuleDefinition;

namespace OrderManagement.ArchitectureTests;

/// <summary>Type-level design rules, checked with ArchUnitNET.</summary>
[Trait("Type", "ArchitectureTests")]
public sealed class DesignRuleTests
{
    private static readonly Architecture Architecture = new ArchLoader()
        .LoadAssemblies(
            typeof(Order).Assembly,
            typeof(ICommandDispatcher).Assembly,
            typeof(OrderManagementDbContext).Assembly,
            typeof(OrderEndpoints).Assembly,
            typeof(WorkerSetup).Assembly)
        .Build();

    [Fact(DisplayName = "Endpoints reach data only through use cases")]
    public void Endpoints_DoNotTouchTheDatabase_TheyGoThroughUseCases() =>
        Types().That().ResideInNamespace("OrderManagement.Api.Endpoints")
            .Should().NotDependOnAny(Types().That().ResideInNamespace("OrderManagement.Infrastructure.Persistence"))
            .Check(Architecture);

    [Fact(DisplayName = "Worker handlers reach data only through use cases")]
    public void WorkerHandlers_DoNotTouchTheDatabase_TheyGoThroughUseCases() =>
        Types().That().ResideInNamespace("OrderManagement.Worker.Handlers")
            .Should().NotDependOnAny(Types().That().ResideInNamespace("OrderManagement.Infrastructure.Persistence"))
            .Check(Architecture);

    [Fact(DisplayName = "Command handlers are named after their command")]
    public void CommandHandlers_AreNamedAfterTheirCommand() =>
        Classes().That().ImplementInterface(typeof(ICommandHandler<,>)).And().ResideInNamespaceMatching(@"^OrderManagement\.Application\.(Orders|Products)")
            .Should().HaveNameEndingWith("CommandHandler")
            .Check(Architecture);

    [Fact(DisplayName = "Query handlers are named after their query")]
    public void QueryHandlers_AreNamedAfterTheirQuery() =>
        Classes().That().ImplementInterface(typeof(IQueryHandler<,>)).And().ResideInNamespaceMatching(@"^OrderManagement\.Application\.(Orders|Products)")
            .Should().HaveNameEndingWith("QueryHandler")
            .Check(Architecture);

    [Fact(DisplayName = "Repositories are internal, so only their ports are visible")]
    public void InfrastructureImplementations_AreInternal_SoOnlyTheirPortsAreVisible() =>
        Classes().That().ResideInNamespace("OrderManagement.Infrastructure.Persistence")
            .And().HaveNameEndingWith("Repository")
            .Should().NotBePublic()
            .Check(Architecture);

    /// <summary>
    /// State changes go through the aggregate's methods, which enforce the rules: no public setter in the domain.
    /// Checked with reflection because it is about accessors, not dependencies.
    /// </summary>
    [Fact(DisplayName = "Domain types have no public setters")]
    public void DomainTypes_HaveNoPublicSetters()
    {
        var publicSetters = typeof(Order).Assembly.GetTypes()
            .Where(type => type is { IsClass: true } && type.Namespace?.StartsWith("OrderManagement.Domain", StringComparison.Ordinal) == true)
            .Where(type => !typeof(Error).IsAssignableFrom(type))
            .SelectMany(type => type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(property => property.SetMethod is { IsPublic: true } && !IsInitOnly(property))
                .Select(property => $"{type.Name}.{property.Name}"))
            .ToList();

        publicSetters.ShouldBeEmpty();
    }

    private static bool IsInitOnly(PropertyInfo property) =>
        property.SetMethod!.ReturnParameter.GetRequiredCustomModifiers().Any(modifier => modifier.FullName == "System.Runtime.CompilerServices.IsExternalInit");
}
