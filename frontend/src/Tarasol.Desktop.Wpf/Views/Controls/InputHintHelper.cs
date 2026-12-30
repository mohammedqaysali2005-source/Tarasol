using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;

namespace Tarasol.Desktop.Wpf.Views.Controls;

/// <summary>
/// Attached properties providing non-intrusive Arabic watermark/placeholder hints
/// for TextBox, PasswordBox, and ComboBox controls without replacing ComboBox templates
/// or adding logical input controls.
/// </summary>
public static class InputHintHelper
{
    public static readonly DependencyProperty PlaceholderProperty = DependencyProperty.RegisterAttached(
        "Placeholder",
        typeof(string),
        typeof(InputHintHelper),
        new FrameworkPropertyMetadata(string.Empty, OnPlaceholderChanged));

    public static readonly DependencyProperty HasTextProperty = DependencyProperty.RegisterAttached(
        "HasText",
        typeof(bool),
        typeof(InputHintHelper),
        new FrameworkPropertyMetadata(false));

    private static readonly DependencyProperty IsHookedProperty = DependencyProperty.RegisterAttached(
        "IsHooked",
        typeof(bool),
        typeof(InputHintHelper),
        new PropertyMetadata(false));

    private static readonly DependencyProperty ComboAdornerProperty = DependencyProperty.RegisterAttached(
        "ComboAdorner",
        typeof(ComboPlaceholderAdorner),
        typeof(InputHintHelper),
        new PropertyMetadata(null));

    public static string GetPlaceholder(DependencyObject obj) => (string)obj.GetValue(PlaceholderProperty);
    public static void SetPlaceholder(DependencyObject obj, string value) => obj.SetValue(PlaceholderProperty, value);

    public static bool GetHasText(DependencyObject obj) => (bool)obj.GetValue(HasTextProperty);
    public static void SetHasText(DependencyObject obj, bool value) => obj.SetValue(HasTextProperty, value);

    private static void OnPlaceholderChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement fe) return;

        if (!(bool)fe.GetValue(IsHookedProperty))
        {
            fe.SetValue(IsHookedProperty, true);
            fe.Loaded += OnControlLoaded;

            switch (fe)
            {
                case TextBox tb:
                    tb.TextChanged += (_, _) => UpdateHasText(tb);
                    UpdateHasText(tb);
                    break;
                case PasswordBox pb:
                    pb.PasswordChanged += (_, _) => UpdateHasText(pb);
                    UpdateHasText(pb);
                    break;
                case ComboBox cb:
                    cb.SelectionChanged += (_, _) => UpdateComboAdorner(cb);
                    cb.AddHandler(TextBoxBase.TextChangedEvent, new TextChangedEventHandler((_, _) => UpdateComboAdorner(cb)));
                    cb.IsKeyboardFocusWithinChanged += (_, _) => UpdateComboAdorner(cb);
                    UpdateHasText(cb);
                    break;
            }
        }
        else if (fe is ComboBox combo)
        {
            UpdateComboAdorner(combo);
        }
    }

    private static void OnControlLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is DependencyObject dp)
        {
            UpdateHasText(dp);
        }

        if (sender is ComboBox cb)
        {
            EnsureComboAdorner(cb);
            UpdateComboAdorner(cb);
        }
    }

    private static void UpdateHasText(DependencyObject d)
    {
        var hasText = d switch
        {
            TextBox tb => !string.IsNullOrEmpty(tb.Text),
            PasswordBox pb => pb.SecurePassword.Length > 0,
            ComboBox cb => cb.SelectedItem is not null || cb.SelectedValue is not null || !string.IsNullOrEmpty(cb.Text),
            _ => false
        };

        SetHasText(d, hasText);
    }

    private static void EnsureComboAdorner(ComboBox cb)
    {
        if (cb.GetValue(ComboAdornerProperty) is ComboPlaceholderAdorner) return;

        var layer = AdornerLayer.GetAdornerLayer(cb);
        if (layer is null) return;

        var adorner = new ComboPlaceholderAdorner(cb);
        cb.SetValue(ComboAdornerProperty, adorner);
        layer.Add(adorner);
    }

    private static void UpdateComboAdorner(ComboBox cb)
    {
        UpdateHasText(cb);
        if (cb.IsLoaded)
        {
            EnsureComboAdorner(cb);
        }

        if (cb.GetValue(ComboAdornerProperty) is ComboPlaceholderAdorner adorner)
        {
            adorner.InvalidateVisual();
        }
    }

    private sealed class ComboPlaceholderAdorner : Adorner
    {
        private readonly ComboBox _comboBox;

        public ComboPlaceholderAdorner(ComboBox comboBox) : base(comboBox)
        {
            _comboBox = comboBox;
            IsHitTestVisible = false;
            Focusable = false;
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            var placeholder = GetPlaceholder(_comboBox);
            if (string.IsNullOrWhiteSpace(placeholder)) return;

            var hasSelection = _comboBox.SelectedItem is not null
                               || _comboBox.SelectedValue is not null
                               || !string.IsNullOrEmpty(_comboBox.Text);
            if (hasSelection) return;

            var width = _comboBox.ActualWidth;
            var height = _comboBox.ActualHeight;
            if (width <= 36 || height <= 12) return;

            var fontFamily = _comboBox.FontFamily ?? new FontFamily("Segoe UI");
            var typeface = new Typeface(fontFamily, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
            var brush = _comboBox.TryFindResource("InkSubtleBrush") as Brush ?? Brushes.Gray;
            var dpi = VisualTreeHelper.GetDpi(_comboBox).PixelsPerDip;

            var maxTextWidth = Math.Max(10, width - 38);
            var formatted = new FormattedText(
                placeholder,
                System.Globalization.CultureInfo.CurrentUICulture,
                _comboBox.FlowDirection,
                typeface,
                Math.Max(11, _comboBox.FontSize - 0.5),
                brush,
                dpi)
            {
                MaxTextWidth = maxTextWidth,
                MaxLineCount = 1,
                Trimming = TextTrimming.CharacterEllipsis
            };

            var originY = Math.Max(0, (height - formatted.Height) / 2.0);
            if (_comboBox.FlowDirection == FlowDirection.RightToLeft)
            {
                // Cancel WPF's automatic RTL Adorner horizontal flip so Arabic glyphs never render mirrored.
                drawingContext.PushTransform(new ScaleTransform(-1, 1, width / 2.0, 0));
                var originX = Math.Max(10.0, width - maxTextWidth - 12.0);
                drawingContext.DrawText(formatted, new Point(originX, originY));
                drawingContext.Pop();
            }
            else
            {
                drawingContext.DrawText(formatted, new Point(12.0, originY));
            }
        }
    }
}
