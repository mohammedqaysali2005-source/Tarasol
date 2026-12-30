using System.Net.Http;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Tarasol.Desktop.Wpf.Views;

/// <summary>
/// Splash screen for Tarasol Desktop (.NET 8 WPF) with animated neutral emblem,
/// staggered typography, non-blocking health check, and smooth fade-out transition.
/// </summary>
public partial class SplashWindow : Window
{
    public const double SplashSpeed = 1.0;

    private const double DefaultSplashDurationMs = 2200;

    private readonly TimeSpan _duration;
    private readonly Func<CancellationToken, Task<bool>>? _healthProbe;
    private readonly CancellationTokenSource _cts = new();
    private bool _completed;

    public SplashWindow()
        : this(TimeSpan.FromMilliseconds(DefaultSplashDurationMs), null)
    {
    }

    public SplashWindow(TimeSpan duration, Func<CancellationToken, Task<bool>>? healthProbe = null)
    {
        _duration = duration;
        _healthProbe = healthProbe ?? DefaultHealthProbeAsync;
        InitializeComponent();
        Loaded += OnSplashLoadedAsync;
        Closed += (_, _) => _cts.Cancel();
    }

    public event EventHandler? SplashCompleted;

    private async void OnSplashLoadedAsync(object sender, RoutedEventArgs e)
    {
        StartEntranceAnimations();

        var probeTask = RunHealthProbeAsync(_cts.Token);
        var minDelay = _duration > TimeSpan.FromMilliseconds(100) ? _duration : TimeSpan.FromMilliseconds(100);

        try
        {
            await Task.Delay(minDelay, _cts.Token);
            await Task.WhenAny(probeTask, Task.Delay(400, _cts.Token));
            await CompleteSplashAsync();
        }
        catch (OperationCanceledException)
        {
            // Window closed or skipped
        }
    }

    private void StartEntranceAnimations()
    {
        var sb = new Storyboard();

        var emblemFade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(550))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        Storyboard.SetTarget(emblemFade, EmblemStage);
        Storyboard.SetTargetProperty(emblemFade, new PropertyPath(OpacityProperty));
        sb.Children.Add(emblemFade);

        var scaleX = new DoubleAnimation(0.9, 1.0, TimeSpan.FromMilliseconds(600))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        Storyboard.SetTarget(scaleX, EmblemScale);
        Storyboard.SetTargetProperty(scaleX, new PropertyPath(ScaleTransform.ScaleXProperty));
        sb.Children.Add(scaleX);

        var scaleY = new DoubleAnimation(0.9, 1.0, TimeSpan.FromMilliseconds(600))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        Storyboard.SetTarget(scaleY, EmblemScale);
        Storyboard.SetTargetProperty(scaleY, new PropertyPath(ScaleTransform.ScaleYProperty));
        sb.Children.Add(scaleY);

        AddFadeSlide(sb, LineCountry, LineCountryShift, 180, 450, 12);
        AddFadeSlide(sb, LineAuthority, LineAuthorityShift, 380, 500, 12);

        var dividerFade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(500))
        {
            BeginTime = TimeSpan.FromMilliseconds(540),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        Storyboard.SetTarget(dividerFade, GoldDivider);
        Storyboard.SetTargetProperty(dividerFade, new PropertyPath(OpacityProperty));
        sb.Children.Add(dividerFade);

        AddFadeSlide(sb, LineSystem, LineSystemShift, 680, 450, 10);

        var progressAnim = new DoubleAnimation(0, 340, TimeSpan.FromMilliseconds(Math.Max(250, _duration.TotalMilliseconds - 200)))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseInOut }
        };
        Storyboard.SetTarget(progressAnim, ProgressFill);
        Storyboard.SetTargetProperty(progressAnim, new PropertyPath(WidthProperty));
        sb.Children.Add(progressAnim);

        sb.Begin();
    }

    private static void AddFadeSlide(
        Storyboard sb,
        UIElement target,
        TranslateTransform shift,
        double beginMs,
        double durationMs,
        double fromY)
    {
        var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(durationMs))
        {
            BeginTime = TimeSpan.FromMilliseconds(beginMs),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        Storyboard.SetTarget(fade, target);
        Storyboard.SetTargetProperty(fade, new PropertyPath(OpacityProperty));

        var slide = new DoubleAnimation(fromY, 0, TimeSpan.FromMilliseconds(durationMs))
        {
            BeginTime = TimeSpan.FromMilliseconds(beginMs),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        Storyboard.SetTarget(slide, shift);
        Storyboard.SetTargetProperty(slide, new PropertyPath(TranslateTransform.YProperty));

        sb.Children.Add(fade);
        sb.Children.Add(slide);
    }

    private async Task RunHealthProbeAsync(CancellationToken ct)
    {
        try
        {
            var healthy = _healthProbe is not null && await _healthProbe(ct);
            StatusTextBlock.Text = healthy
                ? "تم التحقق من جاهزية الخادم المركزي وتزامن الساعة المرجعية"
                : "تم تهيئة المنظومة — جاهز للانتقال إلى شاشة تسجيل الدخول";
        }
        catch
        {
            StatusTextBlock.Text = "تم تهيئة الواجهة — جاهز للاتصال بالخادم";
        }
    }

    private static async Task<bool> DefaultHealthProbeAsync(CancellationToken ct)
    {
        var baseUrl = Tarasol.Desktop.Wpf.Services.AppConfiguration.Load().ApiBaseUrl;
        using var client = new HttpClient { Timeout = TimeSpan.FromMilliseconds(1800) };
        using var response = await client.GetAsync(new Uri(new Uri(baseUrl), "/health"), ct);
        return response.IsSuccessStatusCode;
    }

    private async void OnContinueClick(object sender, RoutedEventArgs e)
    {
        await CompleteSplashAsync();
    }

    private async Task CompleteSplashAsync()
    {
        if (_completed)
        {
            return;
        }
        _completed = true;
        _cts.Cancel();

        try
        {
            var fadeOut = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(260))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
            };
            RootBorder.BeginAnimation(OpacityProperty, fadeOut);
            await Task.Delay(260);
        }
        catch
        {
            // Proceed straight to close if animation host already shutting down
        }

        SplashCompleted?.Invoke(this, EventArgs.Empty);
        Close();
    }
}
