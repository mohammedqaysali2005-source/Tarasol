using System.Windows.Controls;
using System.Windows.Input;
using Tarasol.Desktop.Wpf.ViewModels;

namespace Tarasol.Desktop.Wpf.Views;

public partial class CorrespondenceListView : UserControl
{
    public CorrespondenceListView()
    {
        InitializeComponent();
    }

    private void OnRowDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is CorrespondenceListViewModel vm && vm.SelectedItem is not null)
        {
            vm.OpenSelectedCommand.Execute(vm.SelectedItem);
        }
    }
}
