using FluentAssertions;
using Tarasol.Domain.Exceptions;
using Tarasol.Domain.ValueObjects;
using Xunit;

namespace Tarasol.Domain.Tests;

public sealed class OfficialHijriDateTests
{
    [Fact]
    public void FromServerUtc_Should_Apply_Aden_UtcPlus3_And_Adjustments_Between_Minus2_And_Plus2()
    {
        // 2026-06-16 22:00 UTC is already 2026-06-17 01:00 in Asia/Aden (UTC+3)
        var utcLate = new DateTimeOffset(2026, 6, 16, 22, 0, 0, TimeSpan.Zero);
        var baseline = OfficialHijriDate.FromServerUtc(utcLate, 0);
        var plusOne = OfficialHijriDate.FromServerUtc(utcLate, 1);
        var minusOne = OfficialHijriDate.FromServerUtc(utcLate, -1);

        plusOne.CompareTo(baseline).Should().BeGreaterThan(0);
        minusOne.CompareTo(baseline).Should().BeLessThan(0);

        baseline.ToArabicDisplayString().Should().EndWith("هـ");
        baseline.MonthNameAr.Should().NotBeNullOrWhiteSpace();
    }

    [Theory]
    [InlineData(-3)]
    [InlineData(3)]
    public void FromServerUtc_Should_Reject_Adjustment_Outside_Range(int invalidOffset)
    {
        var act = () => OfficialHijriDate.FromServerUtc(DateTimeOffset.UtcNow, invalidOffset);
        act.Should().Throw<DomainRuleException>().Which.RuleCode.Should().Be("BR-HIJRI-OFFSET");
    }

    [Fact]
    public void Parse_And_ToGregorianDate_Should_RoundTrip()
    {
        var gregorian = new DateOnly(2026, 9, 26);
        var hijri = OfficialHijriDate.FromGregorianDate(gregorian);
        var iso = hijri.ToIsoString();

        var parsed = OfficialHijriDate.Parse(iso);
        parsed.Should().Be(hijri);
        parsed.ToGregorianDate().Should().Be(gregorian);
    }

    [Theory]
    [InlineData("")]
    [InlineData("invalid")]
    [InlineData("1448-13-01")]
    [InlineData("1448-01-35")]
    [InlineData("1200-01-01")]
    public void Invalid_HijriDate_Inputs_Should_Throw_DomainRuleException(string raw)
    {
        var act = () => OfficialHijriDate.Parse(raw);
        act.Should().Throw<DomainRuleException>();
    }
}
