using FluentAssertions;
using Tarasol.Domain.Common;
using Xunit;

namespace Tarasol.Domain.Tests;

public sealed class ArabicTextNormalizerTests
{
    [Theory]
    [InlineData(null, "")]
    [InlineData("   ", "")]
    [InlineData("الأرشيف", "الارشيف")]
    [InlineData("الإدارة", "الاداره")]
    [InlineData("آفاق", "افاق")]
    [InlineData("ٱلله", "الله")]
    [InlineData("المُؤَسَّسَةُ", "الموسسه")]
    [InlineData("شَكْوَى — مُتَابَعَةٌ", "شكوي — متابعه")]
    [InlineData("الشئون القانونية  ", "الشيون القانونيه")]
    [InlineData("الـــتـــعـــمـــيـــم   الإداري", "التعميم الاداري")]
    public void Normalize_Should_Handle_Hamzas_Tashkeel_Tatweel_And_Spaces(string? input, string expected)
    {
        ArabicTextNormalizer.Normalize(input).Should().Be(expected);
    }
}
