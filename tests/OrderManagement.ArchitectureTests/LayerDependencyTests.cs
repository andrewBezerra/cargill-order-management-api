using System.Reflection;
using OrderManagement.Api.Endpoints;
using OrderManagement.Application.Abstractions.Messaging;
using OrderManagement.Domain.Orders;
using OrderManagement.Infrastructure.Persistence;
using OrderManagement.Worker;

namespace OrderManagement.ArchitectureTests;

/// <summary>
/// The dependency rule of the Clean Architecture, checked on the compiled assemblies: dependencies point inwards,
/// and the core does not know about frameworks.
/// </summary>
[Trait("Type", "ArchitectureTests")]
public sealed class LayerDependencyTests
{
    private static readonly Assembly Domain = typeof(Order).Assembly;
    private static readonly Assembly Application = typeof(ICommandDispatcher).Assembly;
    private static readonly Assembly Infrastructure = typeof(OrderManagementDbContext).Assembly;
    private static readonly Assembly Api = typeof(OrderEndpoints).Assembly;
    private static readonly Assembly Worker = typeof(WorkerSetup).Assembly;

    public static TheoryData<string, string> ForbiddenReferences => new()
    {
        // The domain depends on nothing but the base library.
        { Domain.GetName().Name!, "OrderManagement.Application" },
        { Domain.GetName().Name!, "OrderManagement.Infrastructure" },
        { Domain.GetName().Name!, "Microsoft.EntityFrameworkCore" },
        { Domain.GetName().Name!, "Wolverine" },
        { Domain.GetName().Name!, "FluentValidation" },

        // The application layer owns the use cases and the ports, not their implementations.
        { Application.GetName().Name!, "OrderManagement.Infrastructure" },
        { Application.GetName().Name!, "OrderManagement.Api" },
        { Application.GetName().Name!, "Microsoft.EntityFrameworkCore" },
        { Application.GetName().Name!, "Npgsql" },
        { Application.GetName().Name!, "Wolverine" },
        { Application.GetName().Name!, "Microsoft.AspNetCore" },

        // Adapters do not know each other.
        { Infrastructure.GetName().Name!, "OrderManagement.Api" },
        { Infrastructure.GetName().Name!, "OrderManagement.Worker" },
        { Api.GetName().Name!, "OrderManagement.Worker" },
        { Worker.GetName().Name!, "OrderManagement.Api" },
    };

    [Theory(DisplayName = "A layer does not reference what it must not know")]
    [MemberData(nameof(ForbiddenReferences))]
    public void AnAssembly_DoesNotReference_WhatItsLayerMustNotKnow(string assemblyName, string forbiddenPrefix)
    {
        var assembly = new[] { Domain, Application, Infrastructure, Api, Worker }.Single(a => a.GetName().Name == assemblyName);

        var offending = assembly.GetReferencedAssemblies()
            .Select(reference => reference.Name!)
            .Where(name => name.StartsWith(forbiddenPrefix, StringComparison.Ordinal))
            .ToList();

        offending.ShouldBeEmpty($"{assemblyName} must not reference {forbiddenPrefix}");
    }

    [Fact(DisplayName = "The domain references only the base library")]
    public void TheDomain_ReferencesOnlyTheBaseLibrary() =>
        Domain.GetReferencedAssemblies()
            .Select(reference => reference.Name!)
            .ShouldAllBe(name => name.StartsWith("System", StringComparison.Ordinal) || name == "netstandard");
}
