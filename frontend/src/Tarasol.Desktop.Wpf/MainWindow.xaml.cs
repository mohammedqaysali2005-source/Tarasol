using System.Windows;
using System.Windows.Input;
using Tarasol.Desktop.Wpf.ViewModels;

namespace Tarasol.Desktop.Wpf;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
    }

    public MainWindow(MainShellViewModel viewModel)
        : this()
    {
        DataContext = viewModel;
        Loaded += async (_, _) => await viewModel.InitializeShellAsync();
        Closed += async (_, _) => await viewModel.ShutdownShellAsync();
    }

    private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (DataContext is not MainShellViewModel vm)
        {
            return;
        }

        if (e.Key == Key.Escape)
        {
            vm.CloseQuickCommandCommand.Execute(null);
            vm.IsBellOpen = false;
            vm.IsNewMenuOpen = false;
            vm.IsUserMenuOpen = false;
            vm.IsShortcutsHelpOpen = false;
            if (!vm.IsUpdateMandatory) vm.IsUpdatePromptOpen = false;
            e.Handled = true;
            return;
        }

        if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            switch (e.Key)
            {
                case Key.K:
                    vm.OpenQuickCommandCommand.Execute(null);
                    e.Handled = true;
                    break;
                case Key.N:
                    vm.ToggleNewMenuCommand.Execute(null);
                    e.Handled = true;
                    break;
                case Key.S when ReferenceEquals(vm.CurrentScreenViewModel, vm.CardVm) && vm.CardVm.SaveCommand.CanExecute(null):
                    vm.CardVm.SaveCommand.Execute(null);
                    e.Handled = true;
                    break;
            }
        }
        else if (e.Key == Key.F1)
        {
            vm.ToggleShortcutsHelpCommand.Execute(null);
            e.Handled = true;
        }
    }
}
