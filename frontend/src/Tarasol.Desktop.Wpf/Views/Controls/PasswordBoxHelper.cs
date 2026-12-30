using System.Windows;
using System.Windows.Controls;

namespace Tarasol.Desktop.Wpf.Views.Controls;

/// <summary>
/// Attached property allowing strict MVVM binding to WPF PasswordBox.Password without code-behind logic.
/// Always hooks PasswordChanged even when the initial bound ViewModel value is string.Empty.
/// </summary>
public static class PasswordBoxHelper
{
    // Default is null (NOT string.Empty) so initial bindings to string.Empty ALWAYS trigger OnBoundPasswordChanged.
    public static readonly DependencyProperty BoundPasswordProperty = DependencyProperty.RegisterAttached(
        "BoundPassword",
        typeof(string),
        typeof(PasswordBoxHelper),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnBoundPasswordChanged));

    private static readonly DependencyProperty UpdatingPasswordProperty = DependencyProperty.RegisterAttached(
        "UpdatingPassword",
        typeof(bool),
        typeof(PasswordBoxHelper),
        new PropertyMetadata(false));

    private static readonly DependencyProperty IsHookedProperty = DependencyProperty.RegisterAttached(
        "IsHooked",
        typeof(bool),
        typeof(PasswordBoxHelper),
        new PropertyMetadata(false));

    public static string GetBoundPassword(DependencyObject dp) => dp.GetValue(BoundPasswordProperty) as string ?? string.Empty;
    public static void SetBoundPassword(DependencyObject dp, string? value) => dp.SetValue(BoundPasswordProperty, value ?? string.Empty);

    private static void OnBoundPasswordChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not PasswordBox box) return;

        EnsureHooked(box);

        if (!(bool)box.GetValue(UpdatingPasswordProperty))
        {
            var next = e.NewValue as string ?? string.Empty;
            if (!string.Equals(box.Password, next, StringComparison.Ordinal))
            {
                box.PasswordChanged -= HandlePasswordChanged;
                box.Password = next;
                box.PasswordChanged += HandlePasswordChanged;
            }
        }
    }

    private static void EnsureHooked(PasswordBox box)
    {
        if ((bool)box.GetValue(IsHookedProperty)) return;
        box.SetValue(IsHookedProperty, true);
        box.PasswordChanged += HandlePasswordChanged;
        box.Unloaded += HandleUnloaded;
        box.Loaded += HandleLoaded;
    }

    private static void HandleLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is not PasswordBox box) return;
        box.PasswordChanged -= HandlePasswordChanged;
        box.PasswordChanged += HandlePasswordChanged;
    }

    private static void HandleUnloaded(object sender, RoutedEventArgs e)
    {
        if (sender is not PasswordBox box) return;
        box.PasswordChanged -= HandlePasswordChanged;
    }

    private static void HandlePasswordChanged(object sender, RoutedEventArgs e)
    {
        if (sender is not PasswordBox box) return;
        box.SetValue(UpdatingPasswordProperty, true);
        SetBoundPassword(box, box.Password);
        box.SetValue(UpdatingPasswordProperty, false);
    }
}
