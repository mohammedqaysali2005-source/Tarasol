using System.IO;
using System.Text.Json;
using Microsoft.Win32;

namespace Tarasol.Desktop.Wpf.Services;

/// <summary>
/// Runtime endpoint configuration persisted outside Velopack's versioned current\ folder.
/// Priority order:
///   1) TARASOL_API_BASE_URL env var
///   2) GPO Registry Policies\Tarasol\ApiBaseUrl
///   3) %LocalAppData%\Tarasol\client-settings.json (persists across all Velopack updates)
///   4) AppContext.BaseDirectory\appsettings.json (legacy Inno Setup migration source)
/// </summary>
public sealed class AppConfiguration
{
    public const string DefaultApiBaseUrl = "http://localhost:5000";
    public string ApiBaseUrl { get; init; } = DefaultApiBaseUrl;

    public static string GetClientSettingsPath() =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Tarasol",
            "client-settings.json");

    public static bool IsValidServerUrl(string? raw, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(raw)) return false;
        var candidate = raw.Trim().TrimEnd('/');
        if (!Uri.TryCreate(candidate, UriKind.Absolute, out var uri)) return false;
        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
            && !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }
        normalized = candidate;
        return true;
    }

    public static void SaveApiBaseUrl(string rawUrl, string? overrideSettingsPath = null)
    {
        if (!IsValidServerUrl(rawUrl, out var normalized))
        {
            throw new ArgumentException("يرجى إدخال رابط خادم صالح يبدأ بـ https:// أو http://.", nameof(rawUrl));
        }

        var path = string.IsNullOrWhiteSpace(overrideSettingsPath) ? GetClientSettingsPath() : overrideSettingsPath;
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var json = JsonSerializer.Serialize(new { ApiBaseUrl = normalized }, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(path, json);
    }

    public static AppConfiguration Load() =>
        Resolve(
            Environment.GetEnvironmentVariable,
            ReadFromGpoRegistry,
            ReadFromPersistentClientSettings,
            ReadFromLegacyAppSettingsFile,
            PersistMigratedUrl);

    public static AppConfiguration Resolve(
        Func<string, string?> getEnvironmentVariable,
        Func<string?> readGpoRegistry,
        Func<string?> readAppSettingsJson) =>
        Resolve(getEnvironmentVariable, readGpoRegistry, readAppSettingsJson, () => null, null);

    public static AppConfiguration Resolve(
        Func<string, string?> getEnvironmentVariable,
        Func<string?> readGpoRegistry,
        Func<string?> readPersistentClientSettingsJson,
        Func<string?> readLegacyAppSettingsJson,
        Action<string>? migrateLegacyUrl = null)
    {
        var envUrl = getEnvironmentVariable("TARASOL_API_BASE_URL");
        if (IsValidServerUrl(envUrl, out var normalizedEnv))
        {
            return new AppConfiguration { ApiBaseUrl = normalizedEnv };
        }

        var gpoUrl = readGpoRegistry();
        if (IsValidServerUrl(gpoUrl, out var normalizedGpo))
        {
            return new AppConfiguration { ApiBaseUrl = normalizedGpo };
        }

        var persistentUrl = TryParseApiBaseUrl(readPersistentClientSettingsJson());
        if (IsValidServerUrl(persistentUrl, out var normalizedPersistent))
        {
            return new AppConfiguration { ApiBaseUrl = normalizedPersistent };
        }

        var legacyUrl = TryParseApiBaseUrl(readLegacyAppSettingsJson());
        if (IsValidServerUrl(legacyUrl, out var normalizedLegacy))
        {
            try { migrateLegacyUrl?.Invoke(normalizedLegacy); } catch { /* non-fatal */ }
            return new AppConfiguration { ApiBaseUrl = normalizedLegacy };
        }

        return new AppConfiguration();
    }

    private static string? TryParseApiBaseUrl(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("ApiBaseUrl", out var urlProp)
                && urlProp.ValueKind == JsonValueKind.String
                && !string.IsNullOrWhiteSpace(urlProp.GetString()))
            {
                return urlProp.GetString();
            }
        }
        catch
        {
            // Ignore malformed json and fall through to next priority source
        }
        return null;
    }

    private static void PersistMigratedUrl(string normalizedUrl)
    {
        var path = GetClientSettingsPath();
        if (!File.Exists(path))
        {
            SaveApiBaseUrl(normalizedUrl, path);
        }
    }

    private static string? ReadFromGpoRegistry()
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        try
        {
            using var hklmKey = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\Tarasol", writable: false);
            var hklmVal = hklmKey?.GetValue("ApiBaseUrl") as string;
            if (!string.IsNullOrWhiteSpace(hklmVal))
            {
                return hklmVal;
            }

            using var hkcuKey = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Policies\Tarasol", writable: false);
            var hkcuVal = hkcuKey?.GetValue("ApiBaseUrl") as string;
            if (!string.IsNullOrWhiteSpace(hkcuVal))
            {
                return hkcuVal;
            }
        }
        catch
        {
            // Registry read failure falls back cleanly to client-settings.json
        }

        return null;
    }

    private static string? ReadFromPersistentClientSettings()
    {
        var path = GetClientSettingsPath();
        return File.Exists(path) ? File.ReadAllText(path) : null;
    }

    private static string? ReadFromLegacyAppSettingsFile()
    {
        var configPath = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
        return File.Exists(configPath) ? File.ReadAllText(configPath) : null;
    }
}
