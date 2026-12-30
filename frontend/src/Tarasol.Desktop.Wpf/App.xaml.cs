using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using Tarasol.Desktop.Wpf.Services;
using Tarasol.Desktop.Wpf.ViewModels;
using Tarasol.Desktop.Wpf.Views;

namespace Tarasol.Desktop.Wpf;

public partial class App : Application
{
    private ServiceProvider? _serviceProvider;

    public static ServiceProvider BuildServiceProvider()
    {
        var services = new ServiceCollection();
        var config = AppConfiguration.Load();

        services.AddSingleton(config);
        services.AddSingleton<ISessionContext, SessionContext>();
        services.AddSingleton<IRealtimeNotificationService, RealtimeNotificationService>();
        services.AddSingleton<IScannerDeviceService, WiaScannerService>();
        services.AddSingleton<IBrandingService, BrandingService>();
        services.AddSingleton<IAppUpdateEngine, VelopackUpdateEngine>();
        services.AddSingleton<ClientUpdateCoordinator>();
        services.AddTransient<AuthenticatedHttpHandler>();

        services.AddHttpClient<ITarasolApiClient, TarasolApiClient>(client =>
        {
            client.BaseAddress = new Uri(config.ApiBaseUrl);
            client.Timeout = TimeSpan.FromSeconds(45);
        }).AddHttpMessageHandler<AuthenticatedHttpHandler>();

        services.AddTransient<LoginViewModel>();
        services.AddTransient<DashboardViewModel>();
        services.AddTransient<NotificationsViewModel>();
        services.AddTransient<CorrespondenceListViewModel>();
        services.AddTransient<CorrespondenceCardViewModel>();
        services.AddTransient<LetterEditorViewModel>();
        services.AddTransient<ProfileViewModel>();
        services.AddTransient<ScannerStagingViewModel>();
        services.AddTransient<ReferralsInboxViewModel>();
        services.AddTransient<RoutingDispatchViewModel>();
        services.AddTransient<CorrespondenceTimelineViewModel>();
        services.AddTransient<DirectoryViewModel>();
        services.AddTransient<ArchiveBoxesViewModel>();
        services.AddTransient<DocumentViewerViewModel>();
        services.AddTransient<ReportsHubViewModel>();
        services.AddTransient<BarcodeDeliveryViewModel>();
        services.AddTransient<ExecutiveKpiViewModel>();
        services.AddTransient<MainShellViewModel>();

        services.AddTransient<LoginWindow>();
        services.AddTransient<MainWindow>();

        return services.BuildServiceProvider();
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _serviceProvider = BuildServiceProvider();

        var splash = new SplashWindow();
        splash.SplashCompleted += (_, _) => ShowLoginWindow();
        splash.Closed += (_, _) =>
        {
            if (MainWindow is null)
            {
                Shutdown();
            }
        };
        splash.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _serviceProvider?.Dispose();
        base.OnExit(e);
    }

    private void ShowLoginWindow()
    {
        if (_serviceProvider is null)
        {
            Shutdown();
            return;
        }

        var loginVm = _serviceProvider.GetRequiredService<LoginViewModel>();
        var loginWin = new LoginWindow(loginVm);

        loginVm.LoginSucceeded += (_, _) => LaunchMainShellWindow(loginWin);
        loginVm.ServerUrlSaved += (_, _) =>
        {
            var oldSp = _serviceProvider;
            _serviceProvider = BuildServiceProvider();
            ShowLoginWindow();
            loginWin.Close();
            oldSp?.Dispose();
        };
        loginWin.Closed += (_, _) =>
        {
            if (MainWindow == loginWin)
            {
                Shutdown();
            }
        };

        MainWindow = loginWin;
        ShutdownMode = ShutdownMode.OnMainWindowClose;
        loginWin.Show();
    }

    private void LaunchMainShellWindow(Window previousLoginWindow)
    {
        if (_serviceProvider is null)
        {
            return;
        }

        var shellVm = _serviceProvider.GetRequiredService<MainShellViewModel>();
        var mainWin = new MainWindow(shellVm);

        shellVm.LoggedOut += (_, _) =>
        {
            ShowLoginWindow();
            mainWin.Close();
        };

        MainWindow = mainWin;
        mainWin.Show();
        previousLoginWindow.Close();
    }
}
