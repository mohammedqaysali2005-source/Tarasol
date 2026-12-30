using FluentAssertions;
using Xunit;

namespace Tarasol.Integration.Tests;

public sealed class SanityTests
{
    [Fact]
    public void Program_Type_Should_Be_Accessible_For_Integration_Host()
    {
        typeof(Program).Should().NotBeNull();
    }
}
