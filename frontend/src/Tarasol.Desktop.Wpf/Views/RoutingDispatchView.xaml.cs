using System.Windows;
using System.Windows.Controls;
using Tarasol.Desktop.Wpf.ViewModels;

namespace Tarasol.Desktop.Wpf.Views;

public partial class RoutingDispatchView : UserControl
{
    public RoutingDispatchView()
    {
        InitializeComponent();
    }

    private void OnOrgTreeSelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (DataContext is RoutingDispatchViewModel vm)
        {
            vm.SelectedTreeNode = e.NewValue as OrgTreeNode;
        }
    }
}
