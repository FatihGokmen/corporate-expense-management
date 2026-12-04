using System.Reflection;
using NetArchTest.Rules;

namespace Architecture.Tests;

public class LayerDependencyTests
{
    // Each service layer is registered here when it is added to the solution.
    private static readonly Assembly[] DomainAssemblies =
    [
        typeof(BuildingBlocks.Domain.Entity).Assembly,
        typeof(Notification.Domain.Recipient).Assembly,
        typeof(Identity.Domain.Users.User).Assembly,
        typeof(Expense.Domain.Expenses.Money).Assembly,
    ];

    private static readonly Assembly[] ApplicationAssemblies =
    [
        typeof(Notification.Application.DependencyInjection).Assembly,
        typeof(Expense.Application.DependencyInjection).Assembly,
        typeof(BuildingBlocks.Application.Paging.PageRequest).Assembly,
        typeof(Identity.Application.Abstractions.IUserRepository).Assembly,
    ];

    private static readonly string[] Services = ["Identity", "Expense", "Notification"];

    private static readonly string[] FrameworksForbiddenInCore =
    [
        "Microsoft.EntityFrameworkCore",
        "Microsoft.AspNetCore",
        "RabbitMQ.Client",
        "Npgsql",
    ];

    [Fact]
    public void Domain_does_not_depend_on_outer_layers_or_frameworks()
    {
        string[] forbidden =
        [
            .. FrameworksForbiddenInCore,
            "BuildingBlocks.Application",
            "BuildingBlocks.Infrastructure",
            "BuildingBlocks.Web",
            .. ServiceLayers(".Application", ".Infrastructure", ".Api"),
        ];

        foreach (var assembly in DomainAssemblies)
        {
            AssertNoDependency(assembly, forbidden);
        }
    }

    [Fact]
    public void Application_does_not_depend_on_infrastructure_or_frameworks()
    {
        string[] forbidden =
        [
            .. FrameworksForbiddenInCore,
            "BuildingBlocks.Infrastructure",
            "BuildingBlocks.Web",
            .. ServiceLayers(".Infrastructure", ".Api"),
        ];

        foreach (var assembly in ApplicationAssemblies)
        {
            AssertNoDependency(assembly, forbidden);
        }
    }

    private static void AssertNoDependency(Assembly assembly, string[] forbidden)
    {
        var result = Types.InAssembly(assembly)
            .ShouldNot()
            .HaveDependencyOnAny(forbidden)
            .GetResult();

        Assert.True(
            result.IsSuccessful,
            $"{assembly.GetName().Name} has forbidden dependencies in: {string.Join(", ", result.FailingTypeNames ?? [])}");
    }

    private static string[] ServiceLayers(params string[] layers) =>
        [.. Services.SelectMany(service => layers.Select(layer => service + layer))];
}
