using System.IO;
using FluentAssertions;
using NSubstitute;
using Tarasol.Desktop.Wpf.Services;
using Tarasol.Desktop.Wpf.ViewModels;
using Xunit;

namespace Tarasol.Desktop.Tests;

public sealed class Phase9SimplificationWpfTests
{
    [Fact]
    public void ProfileViewModel_Persists_And_Reloads_Notification_Preferences_M1_B08()
    {
        var tempFile = Path.Combine(Path.GetTempPath(), $"tarasol-prefs-{Guid.NewGuid():N}.json");
        try
        {
            var api = Substitute.For<ITarasolApiClient>();
            var session = new SessionContext();

            var vm1 = new ProfileViewModel(api, session, tempFile)
            {
                PrefNewRouting = false,
                PrefReplies = true,
                PrefSlaWarnings = false,
                PrefDocExpiring = true,
                PrefSoundEnabled = false
            };
            vm1.SaveLocalNotificationPreferencesCommand.Execute(null);
            vm1.ErrorMessage.Should().BeNullOrEmpty();
            File.Exists(tempFile).Should().BeTrue();

            var vm2 = new ProfileViewModel(api, session, tempFile);
            vm2.PrefNewRouting.Should().BeFalse();
            vm2.PrefReplies.Should().BeTrue();
            vm2.PrefSlaWarnings.Should().BeFalse();
            vm2.PrefDocExpiring.Should().BeTrue();
            vm2.PrefSoundEnabled.Should().BeFalse();
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }
}
