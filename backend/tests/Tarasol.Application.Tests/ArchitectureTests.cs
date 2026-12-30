using FluentAssertions;
using NetArchTest.Rules;
using Xunit;

namespace Tarasol.Application.Tests;

public sealed class ArchitectureTests
{
    private const string DomainNamespace = "Tarasol.Domain";
    private const string ApplicationNamespace = "Tarasol.Application";
    private const string InfrastructureNamespace = "Tarasol.Infrastructure";
    private const string ApiNamespace = "Tarasol.Api";

    [Fact]
    public void Domain_Should_Not_Have_Dependency_On_Other_Layers_Or_External_Frameworks()
    {
        var domainAssembly = typeof(Tarasol.Domain.AssemblyMarker).Assembly;

        var result = Types.InAssembly(domainAssembly)
            .ShouldNot()
            .HaveDependencyOnAny(
                ApplicationNamespace,
                InfrastructureNamespace,
                ApiNamespace,
                "Microsoft.EntityFrameworkCore",
                "Dapper",
                "Microsoft.Data.SqlClient",
                "MediatR",
                "FluentValidation",
                "Microsoft.AspNetCore")
            .GetResult();

        result.IsSuccessful.Should().BeTrue(
            $"Tarasol.Domain must remain pure. Violations: {string.Join(", ", result.FailingTypeNames ?? [])}");

        var externalAssemblies = domainAssembly.GetReferencedAssemblies()
            .Where(a => a.Name is not null
                        && !a.Name.StartsWith("System", StringComparison.Ordinal)
                        && !a.Name.Equals("netstandard", StringComparison.Ordinal)
                        && !a.Name.Equals("mscorlib", StringComparison.Ordinal))
            .Select(a => a.Name)
            .ToArray();

        externalAssemblies.Should().BeEmpty("Tarasol.Domain must have zero NuGet or project dependencies");
    }

    [Fact]
    public void Application_Should_Not_Have_Dependency_On_Infrastructure_Api_Or_Persistence()
    {
        var applicationAssembly = typeof(Tarasol.Application.AssemblyMarker).Assembly;

        var result = Types.InAssembly(applicationAssembly)
            .ShouldNot()
            .HaveDependencyOnAny(
                InfrastructureNamespace,
                ApiNamespace,
                "Microsoft.EntityFrameworkCore",
                "Dapper",
                "Microsoft.Data.SqlClient",
                "QuestPDF",
                "ClosedXML",
                "Microsoft.AspNetCore")
            .GetResult();

        result.IsSuccessful.Should().BeTrue(
            $"Tarasol.Application must not depend on outer layers. Violations: {string.Join(", ", result.FailingTypeNames ?? [])}");
    }

    [Fact]
    public void Infrastructure_Should_Not_Depend_On_Api()
    {
        var infrastructureAssembly = typeof(Tarasol.Infrastructure.AssemblyMarker).Assembly;

        var result = Types.InAssembly(infrastructureAssembly)
            .ShouldNot()
            .HaveDependencyOn(ApiNamespace)
            .GetResult();

        result.IsSuccessful.Should().BeTrue(
            $"Tarasol.Infrastructure must not depend on Tarasol.Api. Violations: {string.Join(", ", result.FailingTypeNames ?? [])}");
    }
}
