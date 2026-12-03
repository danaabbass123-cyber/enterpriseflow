using System.Reflection;
using EnterpriseFlow.Application;
using EnterpriseFlow.Domain.Organizations;
using NetArchTest.Rules;

namespace EnterpriseFlow.ArchitectureTests;

public class LayerTests
{
    private static readonly Assembly DomainAssembly = typeof(Organization).Assembly;
    private static readonly Assembly ApplicationAssembly = typeof(ApplicationAssemblyMarker).Assembly;

    [Fact]
    public void Domain_does_not_depend_on_other_layers_or_frameworks()
    {
        var result = Types.InAssembly(DomainAssembly)
            .ShouldNot()
            .HaveDependencyOnAny(
                "EnterpriseFlow.Application",
                "EnterpriseFlow.Infrastructure",
                "EnterpriseFlow.Api",
                "Microsoft.EntityFrameworkCore",
                "Microsoft.AspNetCore")
            .GetResult();

        Assert.True(result.IsSuccessful,
            "Domain must stay pure. Broken by: " + string.Join(", ", result.FailingTypeNames ?? []));
    }

    [Fact]
    public void Application_does_not_depend_on_infrastructure_or_api()
    {
        var result = Types.InAssembly(ApplicationAssembly)
            .ShouldNot()
            .HaveDependencyOnAny(
                "EnterpriseFlow.Infrastructure",
                "EnterpriseFlow.Api",
                "Microsoft.EntityFrameworkCore")
            .GetResult();

        Assert.True(result.IsSuccessful,
            "Application must not use Infrastructure. Broken by: " + string.Join(", ", result.FailingTypeNames ?? []));
    }
}