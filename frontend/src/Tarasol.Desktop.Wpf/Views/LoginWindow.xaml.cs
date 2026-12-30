using System.Windows;
using Tarasol.Desktop.Wpf.ViewModels;

namespace Tarasol.Desktop.Wpf.Views;

public partial class LoginWindow : Window
{
    public LoginWindow(LoginViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        Loaded += async (_, _) => await viewModel.InitializeAsync();
    }
}
