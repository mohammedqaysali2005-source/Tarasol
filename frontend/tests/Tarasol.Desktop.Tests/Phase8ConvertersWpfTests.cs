using System.Globalization;
using FluentAssertions;
using Tarasol.Desktop.Wpf.Converters;
using Xunit;

namespace Tarasol.Desktop.Tests;

public sealed class Phase8ConvertersWpfTests
{
    [Theory]
    [InlineData("RoutingReceived", "إحالة")]
    [InlineData("ReplyPosted", "رد")]
    [InlineData("SlaBreach", "مهلة إنجاز")]
    [InlineData("SlaWarning", "مهلة إنجاز")]
    [InlineData("DocumentExpiring", "انتهاء وثيقة")]
    [InlineData("SecurityPinLockout", "أمني")]
    [InlineData("SecurityTamperAlert", "أمني")]
    public void NotificationCategoryToArabicConverter_Translates_All_Server_Categories_M3_B11(string raw, string expected)
    {
        var converter = new NotificationCategoryToArabicConverter();
        converter.Convert(raw, typeof(string), null, CultureInfo.InvariantCulture).Should().Be(expected);
    }

    [Theory]
    [InlineData("ApproachingBreach", "يقترب الانتهاء")]
    [InlineData("NoDueDate", "بدون مهلة")]
    [InlineData("Overdue", "متأخر عن المهلة")]
    [InlineData("OnTrack", "ضمن المهلة")]
    public void SlaStatusToArabicConverter_Translates_Server_SlaHealthState_M3_B11(string raw, string expected)
    {
        var converter = new SlaStatusToArabicConverter();
        converter.Convert(raw, typeof(string), null, CultureInfo.InvariantCulture).Should().Be(expected);
    }
}
