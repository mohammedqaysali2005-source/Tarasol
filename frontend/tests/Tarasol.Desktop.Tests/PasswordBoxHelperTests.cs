using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using FluentAssertions;
using Tarasol.Desktop.Wpf.Views.Controls;
using Xunit;

namespace Tarasol.Desktop.Tests;

public sealed class PasswordBoxHelperTests
{
    private sealed class DummyVm
    {
        public string Pin { get; set; } = string.Empty;
    }

    [Fact]
    public void PasswordBoxHelper_Should_Sync_User_Typing_Even_When_Initial_Bound_Value_Is_Empty()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var vm = new DummyVm { Pin = string.Empty };
                var box = new PasswordBox { DataContext = vm };

                BindingOperations.SetBinding(
                    box,
                    PasswordBoxHelper.BoundPasswordProperty,
                    new Binding(nameof(DummyVm.Pin))
                    {
                        Mode = BindingMode.TwoWay,
                        UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged
                    });

                box.Password = "654321";
                vm.Pin.Should().Be("654321");

                box.Password = "246810";
                vm.Pin.Should().Be("246810");
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (failure is not null)
        {
            throw failure;
        }
    }
}
