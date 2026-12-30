using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using Tarasol.Desktop.Wpf.Api;
using Tarasol.Desktop.Wpf.Services;

namespace Tarasol.Desktop.Wpf.ViewModels;

/// <summary>
/// SCR-02 Employee Profile, Permissions Matrix (Read-Only), Password Policy & Notification Preferences.
/// </summary>
public sealed partial class ProfileViewModel : ViewModelBase
{
    private readonly ITarasolApiClient _api;
    private readonly ISessionContext _session;

    [ObservableProperty]
    private int _selectedTabIndex;

    [ObservableProperty]
    private CurrentUserProfileDto? _profile;

    [ObservableProperty]
    private string _currentPassword = string.Empty;

    [ObservableProperty]
    private string _newPassword = string.Empty;

    [ObservableProperty]
    private string _confirmPassword = string.Empty;

    [ObservableProperty]
    private int _passwordStrengthScore;

    [ObservableProperty]
    private string _passwordStrengthLabel = "يجب أن لا تقل كلمة المرور عن 6 خانات.";

    [ObservableProperty]
    private bool _prefNewRouting = true;

    [ObservableProperty]
    private bool _prefReplies = true;

    [ObservableProperty]
    private bool _prefSlaWarnings = true;

    [ObservableProperty]
    private bool _prefDocExpiring = true;

    [ObservableProperty]
    private bool _prefSoundEnabled = true;

    // Electronic Signature & Official Stamp (Phase 05 PKI)
    [ObservableProperty]
    private MySignatureProfileDto? _signatureProfile;

    [ObservableProperty]
    private BitmapImage? _visualSignaturePreview;

    [ObservableProperty]
    private BitmapImage? _officialStampPreview;

    [ObservableProperty]
    private string _currentSigningPin = string.Empty;

    [ObservableProperty]
    private string _newSigningPin = string.Empty;

    [ObservableProperty]
    private string _confirmSigningPin = string.Empty;

    [ObservableProperty]
    private string _signatureStatusDisplay = "غير مفوّض بالتوقيع الإلكتروني";

    public ObservableCollection<string> PermissionsList { get; } = [];
    public ObservableCollection<short> AllowedYears { get; } = [];

    private readonly string _prefsFilePath;

    public ProfileViewModel(ITarasolApiClient api, ISessionContext session, string? prefsFilePath = null)
    {
        _api = api;
        _session = session;
        _prefsFilePath = prefsFilePath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Tarasol",
            "notification-prefs.json");
        LoadLocalNotificationPreferences();
    }

    public string RlsScopeLabel => Profile?.RlsScopeLevel switch
    {
        1 => "نطاق القسم فقط",
        2 => "نطاق الإدارة",
        3 => "الإدارة والأقسام التابعة",
        4 => "على مستوى الجهة كاملة",
        _ => "غير محدد"
    };

    public string ClearanceLabel => Profile?.ClearanceLevel switch
    {
        1 => "عام",
        2 => "خاص / مقيد",
        3 => "سري",
        4 => "سري للغاية",
        _ => "عام"
    };

    public string UserInitials
    {
        get
        {
            var name = Profile?.FullNameAr?.Trim();
            if (string.IsNullOrWhiteSpace(name)) return "م";
            var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return parts.Length >= 2 ? $"{parts[0][0]}{parts[^1][0]}" : parts[0][..1];
        }
    }

    partial void OnNewPasswordChanged(string value)
    {
        var (score, label) = ClientPolicyHelper.EvaluatePasswordStrength(value);
        PasswordStrengthScore = score;
        PasswordStrengthLabel = label;
    }

    [RelayCommand]
    public async Task LoadAsync()
    {
        await RunSafeAsync(async () =>
        {
            var me = await _api.GetMeAsync();
            ApplyProfile(me);
            await RefreshSignatureProfileCoreAsync();
        });
    }

    private async Task RefreshSignatureProfileCoreAsync()
    {
        try
        {
            var sig = await _api.GetMySignatureProfileAsync();
            SignatureProfile = sig;

            if (!sig.IsSigningEnabled)
            {
                SignatureStatusDisplay = "حسابك غير مفوّض للتوقيع الإلكتروني حالياً (يمكن لمدير تقنية المعلومات تفعيله).";
            }
            else
            {
                SignatureStatusDisplay = sig.CertificateStatus switch
                {
                    SignatureCertificateStatus.Active when sig.MustChangeSigningPin => "بانتظار تغيير رمز التوقيع PIN المؤقت قبل أول توقيع",
                    SignatureCertificateStatus.Active => "شهادة رقمية نشطة ومفعّلة",
                    SignatureCertificateStatus.PendingSetup => "قيد التهيئة",
                    SignatureCertificateStatus.Locked => "مقفلة مؤقتاً بعد 5 محاولات PIN خاطئة",
                    SignatureCertificateStatus.Suspended => "معلقة إدارياً",
                    SignatureCertificateStatus.Revoked => $"مسحوبة نهائياً: {sig.RevocationReasonAr}",
                    _ => "غير محدد"
                };
            }

            if (sig.HasVisualSignature)
            {
                var sigBytes = await _api.GetMyVisualSignatureImageAsync();
                VisualSignaturePreview = sigBytes is { Length: > 0 } ? BytesToBitmap(sigBytes) : null;
            }
            else
            {
                VisualSignaturePreview = null;
            }

            if (sig.OfficialStampId.HasValue)
            {
                var stampBytes = await _api.GetOfficialStampImageAsync(sig.OfficialStampId.Value);
                OfficialStampPreview = stampBytes is { Length: > 0 } ? BytesToBitmap(stampBytes) : null;
            }
            else
            {
                OfficialStampPreview = null;
            }
        }
        catch
        {
            SignatureStatusDisplay = "تعذر تحميل ملف التوقيع الرقمي حالياً.";
        }
    }

    public async Task UploadVisualSignatureBytesAsync(byte[] pngBytes, string fileName = "signature.png")
    {
        if (pngBytes is not { Length: > 0 })
        {
            ErrorMessage = "صورة التوقيع فارغة.";
            return;
        }

        await RunSafeAsync(async () =>
        {
            await _api.UploadMyVisualSignatureAsync(pngBytes, fileName);
            await RefreshSignatureProfileCoreAsync();
        }, "تم حفظ صورة التوقيع المرئي المفرّغة (PNG) في الخزنة المشفّرة.");
    }

    [RelayCommand]
    private async Task UploadVisualSignatureFromFileAsync()
    {
        var dlg = new OpenFileDialog
        {
            Filter = "صور التوقيع|*.png;*.jpg;*.jpeg;*.webp",
            Title = "اختيار صورة التوقيع المرئي"
        };
        if (dlg.ShowDialog() != true) return;
        var bytes = await File.ReadAllBytesAsync(dlg.FileName);
        await UploadVisualSignatureBytesAsync(bytes, Path.GetFileName(dlg.FileName));
    }

    [RelayCommand]
    private async Task ChangeSigningPinAsync()
    {
        ClearMessages();
        var curPin = CurrentSigningPin.Trim();
        var nextPin = NewSigningPin.Trim();
        var confirmPin = ConfirmSigningPin.Trim();
        if (string.IsNullOrWhiteSpace(curPin) || string.IsNullOrWhiteSpace(nextPin))
        {
            ErrorMessage = "يرجى إدخال رمز التوقيع PIN الحالي والجديد.";
            return;
        }
        if (nextPin.Length is < 6 or > 12)
        {
            ErrorMessage = "رمز التوقيع الشخصي (PIN) يجب أن يتكون من 6 إلى 12 خانة.";
            return;
        }
        if (nextPin != confirmPin)
        {
            ErrorMessage = "تأكيد رمز التوقيع PIN غير مطابق.";
            return;
        }

        var ok = await RunSafeAsync(async () =>
        {
            await _api.ChangeMySigningPinAsync(curPin, nextPin);
            await RefreshSignatureProfileCoreAsync();
        }, "تم تحديث رمز التوقيع الشخصي (PIN) وتفعيل الشهادة الرقمية بنجاح.");

        if (ok)
        {
            CurrentSigningPin = string.Empty;
            NewSigningPin = string.Empty;
            ConfirmSigningPin = string.Empty;
        }
    }

    private static BitmapImage BytesToBitmap(byte[] bytes)
    {
        using var ms = new MemoryStream(bytes);
        var bmp = new BitmapImage();
        bmp.BeginInit();
        bmp.CacheOption = BitmapCacheOption.OnLoad;
        bmp.StreamSource = ms;
        bmp.EndInit();
        bmp.Freeze();
        return bmp;
    }

    public void SyncFromSession()
    {
        if (_session.CurrentUser is not null)
        {
            ApplyProfile(_session.CurrentUser);
        }
    }

    private void ApplyProfile(CurrentUserProfileDto me)
    {
        Profile = me;
        PermissionsList.Clear();
        foreach (var p in me.EffectivePermissions.OrderBy(x => x))
        {
            PermissionsList.Add(p);
        }

        AllowedYears.Clear();
        foreach (var y in me.AllowedHijriYears.OrderByDescending(y => y))
        {
            AllowedYears.Add(y);
        }

        OnPropertyChanged(nameof(RlsScopeLabel));
        OnPropertyChanged(nameof(ClearanceLabel));
        OnPropertyChanged(nameof(UserInitials));
    }

    [RelayCommand]
    private async Task ChangePasswordAsync()
    {
        ClearMessages();
        if (string.IsNullOrWhiteSpace(CurrentPassword) || string.IsNullOrWhiteSpace(NewPassword))
        {
            ErrorMessage = "يرجى إدخال كلمة المرور الحالية والجديدة.";
            return;
        }
        if (NewPassword != ConfirmPassword)
        {
            ErrorMessage = "تأكيد كلمة المرور غير مطابق.";
            return;
        }
        var (score, label) = ClientPolicyHelper.EvaluatePasswordStrength(NewPassword);
        if (score < 4)
        {
            ErrorMessage = label;
            return;
        }

        var ok = await RunSafeAsync(async () =>
        {
            await _api.ChangePasswordAsync(CurrentPassword, NewPassword);
        }, "تم تحديث كلمة المرور بنجاح وفق سياسة المنع التاريخي (آخر 5 كلمات).");

        if (ok)
        {
            CurrentPassword = string.Empty;
            NewPassword = string.Empty;
            ConfirmPassword = string.Empty;
            SyncFromSession();
        }
    }

    private sealed record LocalNotificationPrefs(bool NewRouting, bool Replies, bool SlaWarnings, bool DocExpiring, bool SoundEnabled);

    private void LoadLocalNotificationPreferences()
    {
        try
        {
            if (!File.Exists(_prefsFilePath)) return;
            var json = File.ReadAllText(_prefsFilePath);
            var prefs = System.Text.Json.JsonSerializer.Deserialize<LocalNotificationPrefs>(json);
            if (prefs is null) return;
            PrefNewRouting = prefs.NewRouting;
            PrefReplies = prefs.Replies;
            PrefSlaWarnings = prefs.SlaWarnings;
            PrefDocExpiring = prefs.DocExpiring;
            PrefSoundEnabled = prefs.SoundEnabled;
        }
        catch
        {
            // Keep default preferences if local file cannot be read.
        }
    }

    [RelayCommand]
    private void SaveLocalNotificationPreferences()
    {
        ClearMessages();
        try
        {
            var dir = Path.GetDirectoryName(_prefsFilePath);
            if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);
            var prefs = new LocalNotificationPrefs(PrefNewRouting, PrefReplies, PrefSlaWarnings, PrefDocExpiring, PrefSoundEnabled);
            File.WriteAllText(_prefsFilePath, System.Text.Json.JsonSerializer.Serialize(prefs));
            SuccessMessage = "تم حفظ تفضيلات التنبيه لهذه المحطة بنجاح.";
        }
        catch (Exception ex)
        {
            ErrorMessage = $"تعذر حفظ تفضيلات التنبيه: {ex.Message}";
        }
    }
}
