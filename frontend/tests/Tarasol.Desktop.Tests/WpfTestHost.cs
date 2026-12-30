using System.IO.Packaging;
using System.Windows;
using Xunit;

namespace Tarasol.Desktop.Tests;

[CollectionDefinition("WpfAppCollection", DisableParallelization = true)]
public sealed class WpfAppCollectionDefinition;

/// <summary>
/// Serializes single-instance WPF Application creation and STA thread execution across all test classes.
/// </summary>
public static class WpfTestHost
{
    private static readonly object InitLock = new();
    private static bool _initialized;

    public static void RunOnSta(Action action)
    {
        Exception? captured = null;
        var thread = new Thread(() =>
        {
            try
            {
                EnsureInitialized();
                action();
            }
            catch (Exception ex)
            {
                captured = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (captured is not null)
        {
            throw new AggregateException("STA UI test failed.", captured);
        }
    }

    private static void EnsureInitialized()
    {
        lock (InitLock)
        {
            if (_initialized && Application.Current is not null)
            {
                return;
            }

            _ = PackUriHelper.UriSchemePack;
            if (Application.Current is null)
            {
                var app = new Tarasol.Desktop.Wpf.App
                {
                    ShutdownMode = ShutdownMode.OnExplicitShutdown
                };
                app.InitializeComponent();
            }
            _initialized = true;
        }
    }
}
