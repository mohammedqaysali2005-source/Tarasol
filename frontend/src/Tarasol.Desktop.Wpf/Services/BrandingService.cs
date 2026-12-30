using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using Tarasol.Desktop.Wpf.Api;

namespace Tarasol.Desktop.Wpf.Services;

public interface IBrandingService
{
    AuthorityBrandingDto Current { get; }
    BitmapImage? CustomLogoImage { get; }
    event EventHandler? BrandingChanged;
    Task RefreshAsync(CancellationToken ct = default);
}

public sealed partial class BrandingService : ObservableObject, IBrandingService
{
    private readonly ITarasolApiClient _api;

    [ObservableProperty]
    private AuthorityBrandingDto _current = CreateDefault();

    [ObservableProperty]
    private BitmapImage? _customLogoImage;

    public event EventHandler? BrandingChanged;

    public BrandingService(ITarasolApiClient api)
    {
        _api = api;
    }

    public async Task RefreshAsync(CancellationToken ct = default)
    {
        try
        {
            var dto = await _api.GetBrandingAsync(ct);
            BitmapImage? logoBitmap = null;

            if (dto.HasCustomLogo && (string.IsNullOrWhiteSpace(dto.LogoMimeType) || dto.LogoMimeType.Contains("png", StringComparison.OrdinalIgnoreCase)))
            {
                try
                {
                    var bytes = await _api.GetBrandingLogoAsync(ct);
                    if (bytes.Length > 8)
                    {
                        logoBitmap = DocumentRenderHelper.BytesToBitmapImage(bytes);
                    }
                }
                catch
                {
                    logoBitmap = null;
                }
            }

            Current = dto;
            CustomLogoImage = logoBitmap;
            ApplyDynamicThemeResources(dto);
            BrandingChanged?.Invoke(this, EventArgs.Empty);
        }
        catch
        {
            // Keep graceful offline fallback
        }
    }

    private static void ApplyDynamicThemeResources(AuthorityBrandingDto dto)
    {
        var app = Application.Current;
        if (app is null) return;

        void Apply()
        {
            UpdateBrushAndColor(app.Resources, "PrimaryForestColor", "PrimaryForestBrush", dto.PrimaryColorHex);
            UpdateBrushAndColor(app.Resources, "DeepForestColor", "DeepForestBrush", dto.DeepColorHex);
            UpdateBrushAndColor(app.Resources, "RoyalGoldColor", "RoyalGoldBrush", dto.AccentGoldHex);
        }

        if (app.Dispatcher.CheckAccess())
        {
            Apply();
        }
        else
        {
            _ = app.Dispatcher.BeginInvoke(Apply);
        }
    }

    private static void UpdateBrushAndColor(ResourceDictionary res, string colorKey, string brushKey, string hex)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(hex) || !hex.StartsWith('#')) return;
            var color = (Color)ColorConverter.ConvertFromString(hex);
            if (res.Contains(colorKey)) res[colorKey] = color;
            if (res.Contains(brushKey)) res[brushKey] = new SolidColorBrush(color);
        }
        catch
        {
            // Ignore malformed color values gracefully
        }
    }

    private static AuthorityBrandingDto CreateDefault() => new(
        "منظومة الإدارة الإلكترونية",
        "نظام تراسل للمراسلات الإدارية",
        "تراسل",
        string.Empty,
        "الرقم المرجعي: {{RegistryNumber}}\nالتاريخ الهجري: {{HijriDate}}\nالموافق: {{GregorianDate}}",
        "وثيقة رسمية صادرة إلكترونياً عبر نظام «تراسل»",
        string.Empty,
        "{{AuthorityShortName}} | {{Username}} | {{ServerUtc}} | {{RegistryNumber}}",
        "#0F4C4C",
        "#0D3A34",
        "#C9A65B",
        true,
        true,
        false,
        "image/png",
        "default-official-logo",
        "/api/directory/branding/logo",
        "الجهة الخارجية (أ)",
        "Electronic Administration System",
        "",
        "Tarasol Correspondence Management System",
        29,
        0.05d,
        true);
}
