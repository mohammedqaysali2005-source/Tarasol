using FluentAssertions;
using Tarasol.Desktop.Wpf.Converters;
using Tarasol.Desktop.Wpf.Services;
using Xunit;

namespace Tarasol.Desktop.Tests;

public sealed class Phase5AuthSigningWpfTests
{
    [Fact]
    public void ClientPolicyHelper_Enforces_Six_Char_Minimum_Password_Policy()
    {
        var (scoreShort, labelShort) = ClientPolicyHelper.EvaluatePasswordStrength("12345");
        scoreShort.Should().BeLessThan(2);
        labelShort.Should().Be("يجب أن لا تقل كلمة المرور عن 6 خانات.");

        var (scoreSix, labelSix) = ClientPolicyHelper.EvaluatePasswordStrength("123456");
        scoreSix.Should().BeGreaterOrEqualTo(2);
        labelSix.Should().Contain("مطابقة للسياسة");

        var (scoreSpaces, _) = ClientPolicyHelper.EvaluatePasswordStrength("      ");
        scoreSpaces.Should().Be(0);
    }

    [Fact]
    public void DigitalSignatureStatusToArabicConverter_Maps_All_Statuses_To_Arabic()
    {
        var conv = new DigitalSignatureStatusToArabicConverter();
        conv.Convert("Valid", typeof(string), null, System.Globalization.CultureInfo.InvariantCulture)
            .Should().Be("سارٍ ومعتمد");
        conv.Convert("RevokedByReissue", typeof(string), null, System.Globalization.CultureInfo.InvariantCulture)
            .Should().Be("مُبطَل لإعادة الإصدار");
    }
}
