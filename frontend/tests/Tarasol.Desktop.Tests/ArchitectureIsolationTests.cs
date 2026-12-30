using FluentAssertions;
using Xunit;

namespace Tarasol.Desktop.Tests;

public sealed class ArchitectureIsolationTests
{
    [Fact]
    public void Desktop_Assembly_Should_Have_Zero_References_To_Backend_Or_Database()
    {
        var desktopAssembly = typeof(Tarasol.Desktop.Wpf.App).Assembly;
        var referencedNames = desktopAssembly.GetReferencedAssemblies()
            .Select(a => a.Name ?? string.Empty)
            .ToArray();

        referencedNames.Should().NotContain(n =>
            n.StartsWith("Tarasol.Domain", StringComparison.OrdinalIgnoreCase) ||
            n.StartsWith("Tarasol.Application", StringComparison.OrdinalIgnoreCase) ||
            n.StartsWith("Tarasol.Infrastructure", StringComparison.OrdinalIgnoreCase) ||
            n.StartsWith("Tarasol.Api", StringComparison.OrdinalIgnoreCase) ||
            n.Contains("EntityFrameworkCore", StringComparison.OrdinalIgnoreCase) ||
            n.Contains("SqlClient", StringComparison.OrdinalIgnoreCase) ||
            n.Contains("Dapper", StringComparison.OrdinalIgnoreCase));
    }
}
