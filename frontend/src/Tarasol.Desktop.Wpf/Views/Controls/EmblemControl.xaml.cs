using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace Tarasol.Desktop.Wpf.Views.Controls;

/// <summary>
/// Default Tarasol emblem control supporting Primary Color, Gold, White, and Teal variants.
/// Preserves custom server-uploaded logo overrides when supplied via <see cref="CustomLogoSource"/>.
/// </summary>
public partial class EmblemControl : UserControl
{
    private const string ColorLogoUri = "pack://application:,,,/Tarasol.Desktop.Wpf;component/Assets/Brand/Logo_Primary_Color_Transparent.png";
    private const string GoldLogoUri = "pack://application:,,,/Tarasol.Desktop.Wpf;component/Assets/Brand/Logo_Monochrome_Gold.png";
    private const string WhiteLogoUri = "pack://application:,,,/Tarasol.Desktop.Wpf;component/Assets/Brand/Logo_Monochrome_White.png";
    private const string TealLogoUri = "pack://application:,,,/Tarasol.Desktop.Wpf;component/Assets/Brand/Logo_Monochrome_Teal.png";

    public static readonly DependencyProperty EmblemSizeProperty = DependencyProperty.Register(
        nameof(EmblemSize),
        typeof(double),
        typeof(EmblemControl),
        new PropertyMetadata(96d));

    public static readonly DependencyProperty ShowTitleProperty = DependencyProperty.Register(
        nameof(ShowTitle),
        typeof(bool),
        typeof(EmblemControl),
        new PropertyMetadata(false));

    public static readonly DependencyProperty AnimateGlowProperty = DependencyProperty.Register(
        nameof(AnimateGlow),
        typeof(bool),
        typeof(EmblemControl),
        new PropertyMetadata(false, OnAnimateGlowChanged));

    public static readonly DependencyProperty TitleForegroundProperty = DependencyProperty.Register(
        nameof(TitleForeground),
        typeof(Brush),
        typeof(EmblemControl),
        new PropertyMetadata(new SolidColorBrush(Color.FromRgb(0xFB, 0xF9, 0xF5))));

    public static readonly DependencyProperty SubtitleForegroundProperty = DependencyProperty.Register(
        nameof(SubtitleForeground),
        typeof(Brush),
        typeof(EmblemControl),
        new PropertyMetadata(new SolidColorBrush(Color.FromRgb(0xE6, 0xC9, 0x82))));

    public static readonly DependencyProperty SubtitleTextProperty = DependencyProperty.Register(
        nameof(SubtitleText),
        typeof(string),
        typeof(EmblemControl),
        new PropertyMetadata("نظام تراسل للمراسلات الإدارية"));

    public static readonly DependencyProperty CustomLogoSourceProperty = DependencyProperty.Register(
        nameof(CustomLogoSource),
        typeof(ImageSource),
        typeof(EmblemControl),
        new PropertyMetadata(null, OnLogoInputChanged));

    public static readonly DependencyProperty LogoToneProperty = DependencyProperty.Register(
        nameof(LogoTone),
        typeof(string),
        typeof(EmblemControl),
        new PropertyMetadata("Color", OnLogoInputChanged));

    private Storyboard? _glowStoryboard;

    public EmblemControl()
    {
        InitializeComponent();
        UpdateLogoSource();
        Loaded += (_, _) => UpdateGlowAnimation();
        Unloaded += (_, _) => _glowStoryboard?.Stop();
    }

    public double EmblemSize
    {
        get => (double)GetValue(EmblemSizeProperty);
        set => SetValue(EmblemSizeProperty, value);
    }

    public bool ShowTitle
    {
        get => (bool)GetValue(ShowTitleProperty);
        set => SetValue(ShowTitleProperty, value);
    }

    public bool AnimateGlow
    {
        get => (bool)GetValue(AnimateGlowProperty);
        set => SetValue(AnimateGlowProperty, value);
    }

    public Brush TitleForeground
    {
        get => (Brush)GetValue(TitleForegroundProperty);
        set => SetValue(TitleForegroundProperty, value);
    }

    public Brush SubtitleForeground
    {
        get => (Brush)GetValue(SubtitleForegroundProperty);
        set => SetValue(SubtitleForegroundProperty, value);
    }

    public string SubtitleText
    {
        get => (string)GetValue(SubtitleTextProperty);
        set => SetValue(SubtitleTextProperty, value);
    }

    public ImageSource? CustomLogoSource
    {
        get => (ImageSource?)GetValue(CustomLogoSourceProperty);
        set => SetValue(CustomLogoSourceProperty, value);
    }

    /// <summary>
    /// Built-in official logo tone when no custom logo is uploaded: "Color" (default), "Gold", "White", or "Teal".
    /// </summary>
    public string LogoTone
    {
        get => (string)GetValue(LogoToneProperty);
        set => SetValue(LogoToneProperty, value);
    }

    private static void OnLogoInputChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is EmblemControl control)
        {
            control.UpdateLogoSource();
        }
    }

    private void UpdateLogoSource()
    {
        if (LogoImage is null)
        {
            return;
        }

        if (CustomLogoSource is not null)
        {
            LogoImage.Source = CustomLogoSource;
            return;
        }

        var uri = (LogoTone ?? "Color").Trim().ToLowerInvariant() switch
        {
            "gold" => GoldLogoUri,
            "white" => WhiteLogoUri,
            "teal" => TealLogoUri,
            _ => ColorLogoUri
        };

        try
        {
            LogoImage.Source = new BitmapImage(new Uri(uri, UriKind.Absolute));
        }
        catch
        {
            // Keep safe fallback if pack resource cannot initialize in a minimal test host
        }
    }

    private static void OnAnimateGlowChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is EmblemControl control && control.IsLoaded)
        {
            control.UpdateGlowAnimation();
        }
    }

    private void UpdateGlowAnimation()
    {
        if (!AnimateGlow)
        {
            _glowStoryboard?.Stop();
            return;
        }

        if (_glowStoryboard is null)
        {
            var anim = new DoubleAnimation
            {
                From = 0.12,
                To = 0.36,
                Duration = TimeSpan.FromSeconds(1.8),
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            };
            Storyboard.SetTarget(anim, ShimmerRing);
            Storyboard.SetTargetProperty(anim, new PropertyPath(OpacityProperty));
            _glowStoryboard = new Storyboard();
            _glowStoryboard.Children.Add(anim);
        }

        _glowStoryboard.Begin();
    }
}
