using Velopack;

namespace Tarasol.Desktop.Wpf;

public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        // Handles Velopack install/update/uninstall lifecycle hooks before WPF starts.
        VelopackApp.Build().Run();

        var app = new App();
        app.InitializeComponent();
        app.Run();
    }
}
