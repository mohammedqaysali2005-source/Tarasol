using FluentAssertions;
using Tarasol.Domain.Exceptions;
using Xunit;

namespace Tarasol.Domain.Tests;

public sealed class SanityTests
{
    [Fact]
    public void DomainRuleException_Should_Expose_RuleCode()
    {
        var ex = new DomainRuleException("BR-01", "رسالة اختبارية");
        ex.RuleCode.Should().Be("BR-01");
        ex.Message.Should().Be("رسالة اختبارية");
    }
}
