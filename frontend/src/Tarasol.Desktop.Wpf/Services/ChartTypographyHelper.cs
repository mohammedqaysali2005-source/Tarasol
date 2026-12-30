using System.Windows;
using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using SkiaSharp;

namespace Tarasol.Desktop.Wpf.Services;

/// <summary>
/// Provides the embedded Alexandria SKTypeface for LiveChartsCore SkiaSharp rendering without mirror distortion.
/// </summary>
public static class ChartTypographyHelper
{
    private static readonly Lazy<SKTypeface> LazyTypeface = new(LoadEmbeddedAlexandriaTypeface);
    private static int _configured;

    public static SKTypeface ArabicTypeface => LazyTypeface.Value;

    public static void EnsureInitialized()
    {
        if (Interlocked.Exchange(ref _configured, 1) == 0)
        {
            var typeface = ArabicTypeface;
            LiveCharts.Configure(cfg => cfg.HasTextSettings(new TextSettings { DefaultTypeface = typeface }));
        }
    }

    public static SolidColorPaint CreateLabelPaint(string hexColor)
    {
        EnsureInitialized();
        return new SolidColorPaint(SKColor.Parse(hexColor))
        {
            SKTypeface = ArabicTypeface
        };
    }

    private static SKTypeface LoadEmbeddedAlexandriaTypeface()
    {
        try
        {
            if (Application.Current is not null)
            {
                var uri = new Uri("pack://application:,,,/Tarasol.Desktop.Wpf;component/Assets/Fonts/Alexandria-Regular.ttf", UriKind.Absolute);
                var streamInfo = Application.GetResourceStream(uri);
                if (streamInfo?.Stream is not null)
                {
                    using var s = streamInfo.Stream;
                    return SKTypeface.FromStream(s) ?? SKTypeface.Default;
                }
            }
        }
        catch
        {
            // Fall back gracefully in headless or design-time contexts.
        }

        return SKTypeface.FromFamilyName("Tahoma") ?? SKTypeface.Default;
    }
}
