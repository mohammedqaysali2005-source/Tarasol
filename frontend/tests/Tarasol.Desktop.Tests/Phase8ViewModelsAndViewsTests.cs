using System.Net;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Tarasol.Desktop.Wpf.Api;
using Tarasol.Desktop.Wpf.Services;
using Tarasol.Desktop.Wpf.ViewModels;
using Tarasol.Desktop.Wpf.Views;
using Xunit;

namespace Tarasol.Desktop.Tests;

[Collection("WpfAppCollection")]
public sealed class Phase8ViewModelsAndViewsTests
{
    private static void RunOnSta(Action action) => WpfTestHost.RunOnSta(action);

    [Fact]
    public void DependencyInjection_Container_Resolves_All_Phase8_Services_ViewModels_And_Windows()
    {
        RunOnSta(() =>
        {
            using var sp = Tarasol.Desktop.Wpf.App.BuildServiceProvider();
            sp.GetRequiredService<ITarasolApiClient>().Should().NotBeNull();
            sp.GetRequiredService<ISessionContext>().Should().NotBeNull();
            sp.GetRequiredService<IRealtimeNotificationService>().Should().NotBeNull();
            sp.GetRequiredService<LoginViewModel>().Should().NotBeNull();
            sp.GetRequiredService<DashboardViewModel>().Should().NotBeNull();
            sp.GetRequiredService<NotificationsViewModel>().Should().NotBeNull();
            sp.GetRequiredService<CorrespondenceListViewModel>().Should().NotBeNull();
            sp.GetRequiredService<CorrespondenceCardViewModel>().Should().NotBeNull();
            sp.GetRequiredService<LetterEditorViewModel>().Should().NotBeNull();
            sp.GetRequiredService<ProfileViewModel>().Should().NotBeNull();
            sp.GetRequiredService<MainShellViewModel>().Should().NotBeNull();

            var loginWin = sp.GetRequiredService<LoginWindow>();
            loginWin.FlowDirection.Should().Be(FlowDirection.RightToLeft);
            loginWin.Close();

            var mainWin = sp.GetRequiredService<Tarasol.Desktop.Wpf.MainWindow>();
            mainWin.FlowDirection.Should().Be(FlowDirection.RightToLeft);
            mainWin.Close();
        });
    }

    [Fact]
    public async Task LoginViewModel_Blocks_ItAdmin_And_Enforces_MustChangePassword()
    {
        var api = Substitute.For<ITarasolApiClient>();
        var session = new SessionContext();
        var vm = new LoginViewModel(api, session);

        var adminProfile = new CurrentUserProfileDto(
            Guid.NewGuid(), Guid.NewGuid(), "it.admin", "مدير النظام", "مدير تقنية المعلومات",
            Guid.NewGuid(), "إدارة تقنية المعلومات", null, null, "ItSystemAdmin", "مدير النظام",
            true, 4, 4, false, [1448], [], DateTimeOffset.UtcNow, "1448-05-01");

        api.LoginAsync("it.admin", "Pass@12345", Arg.Any<CancellationToken>())
            .Returns(new AuthLoginResponse("tok", "ref", DateTimeOffset.UtcNow.AddMinutes(15), DateTimeOffset.UtcNow.AddHours(8), adminProfile));

        vm.Username = "it.admin";
        vm.Password = "Pass@12345";
        await vm.SignInCommand.ExecuteAsync(null);

        vm.ErrorMessage.Should().Contain("لبوابة الإدارة الشبكية");
        await api.Received(1).LogoutAsync(Arg.Any<CancellationToken>());

        var staffFirstLogin = adminProfile with { IsAdminApp = false, RoleCode = "Clerk", MustChangePassword = true };
        api.LoginAsync("clerk1", "Pass@12345", Arg.Any<CancellationToken>())
            .Returns(new AuthLoginResponse("tok2", "ref2", DateTimeOffset.UtcNow.AddMinutes(15), DateTimeOffset.UtcNow.AddHours(8), staffFirstLogin));

        vm.Username = "clerk1";
        vm.Password = "Pass@12345";
        await vm.SignInCommand.ExecuteAsync(null);

        vm.IsForceChangePasswordMode.Should().BeTrue();
    }

    [Fact]
    public void SessionContext_Computes_Local_Time_And_Filters_Sidebar_Permissions()
    {
        var session = new SessionContext();
        var fixedServerUtc = new DateTimeOffset(2026, 6, 15, 9, 0, 0, TimeSpan.Zero);
        session.UpdateProfile(new CurrentUserProfileDto(
            Guid.NewGuid(), Guid.NewGuid(), "emp1", "موظف تجريبي", "كاتب",
            Guid.NewGuid(), "الإدارة التجريبية", null, null, "Clerk", "كاتب",
            false, 2, 1, false, [1448], ["Inbox.Read"], fixedServerUtc, "1448-06-29"));

        session.CurrentServerLocalTime.Offset.Should().Be(TimeSpan.FromHours(3));
        session.CurrentServerLocalTime.Hour.Should().Be(12);
        session.HasPermission("Inbox.Read").Should().BeTrue();
        session.HasPermission("Reports.Read").Should().BeFalse();

        var (_, labelWeak) = ClientPolicyHelper.EvaluatePasswordStrength("12345");
        labelWeak.Should().Be("يجب أن لا تقل كلمة المرور عن 6 خانات.");
        var (scoreStrong, _) = ClientPolicyHelper.EvaluatePasswordStrength("Tarasol@Demo2026!");
        scoreStrong.Should().Be(4);
    }

    [Fact]
    public void CorrespondenceCardView_Tab1_Enforces_Max_25_Visible_Input_Fields()
    {
        RunOnSta(() =>
        {
            var view = new CorrespondenceCardView();
            var tabControl = FindVisualChild<TabControl>(view);
            tabControl.Should().NotBeNull();

            var firstTabContent = (DependencyObject)((TabItem)tabControl!.Items[0]).Content;
            var inputCount = CountInputControls(firstTabContent);
            inputCount.Should().BeLessThanOrEqualTo(25, "Tab 1 must obey the <= 25 fields density rule");
            inputCount.Should().BeGreaterThanOrEqualTo(10);
        });
    }

    [Fact]
    public void All_Phase8_UserControls_Instantiate_With_RightToLeft()
    {
        RunOnSta(() =>
        {
            var views = new UserControl[]
            {
                new DashboardView(),
                new NotificationsView(),
                new CorrespondenceListView(),
                new CorrespondenceCardView(),
                new LetterEditorView(),
                new ProfileView()
            };

            foreach (var v in views)
            {
                v.FlowDirection.Should().Be(FlowDirection.RightToLeft);
            }
        });
    }

    private static T? FindVisualChild<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < LogicalTreeHelper.GetChildren(root).OfType<object>().Count(); i++)
        {
            var child = LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>().ElementAtOrDefault(i);
            if (child is T match) return match;
            if (child is not null)
            {
                var found = FindVisualChild<T>(child);
                if (found is not null) return found;
            }
        }
        return null;
    }

    private static int CountInputControls(DependencyObject root)
    {
        var count = 0;
        if (root is TextBox or ComboBox or PasswordBox or DatePicker or CheckBox)
        {
            count++;
        }

        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            count += CountInputControls(child);
        }
        return count;
    }
}
