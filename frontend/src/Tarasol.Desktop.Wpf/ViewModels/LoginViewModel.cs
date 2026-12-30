using System.Net;
using System.Windows.Media;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tarasol.Desktop.Wpf.Services;

namespace Tarasol.Desktop.Wpf.ViewModels;

/// <summary>
/// SCR-01 Login & forced initial password-change ViewModel.
/// </summary>
public sealed partial class LoginViewModel : ViewModelBase
{
    private readonly ITarasolApiClient _api;
    private readonly ISessionContext _session;
    private readonly IBrandingService? _branding;
    private readonly ClientUpdateCoordinator? _updater;
    private readonly AppConfiguration? _config;
    private DispatcherTimer? _lockTimer;

    [ObservableProperty]
    private string _username = string.Empty;

    [ObservableProperty]
    private string _password = string.Empty;

    [ObservableProperty]
    private bool _isPasswordVisible;

    [ObservableProperty]
    private bool _isServerOnline = true;

    [ObservableProperty]
    private string _serverStatusText = "متصل بالخادم المركزي";

    [ObservableProperty]
    private short _activeHijriYear = 1448;

    [ObservableProperty]
    private int _lockoutRemainingSeconds;

    [ObservableProperty]
    private bool _isForceChangePasswordMode;

    [ObservableProperty]
    private string _newPassword = string.Empty;

    [ObservableProperty]
    private string _confirmPassword = string.Empty;

    [ObservableProperty]
    private int _passwordStrengthScore;

    [ObservableProperty]
    private string _passwordStrengthLabel = "أدخل كلمة مرور جديدة مطابقة للسياسة";

    [ObservableProperty]
    private string _brandingHeadline = "منظومة الإدارة الإلكترونية · منظومة تراسل المؤسسية";

    [ObservableProperty]
    private string _authorityTitleAr = "الجهة الحكومية / المؤسسة";

    [ObservableProperty]
    private ImageSource? _customLogoSource;

    [ObservableProperty]
    private bool _isServerSettingsOpen;

    [ObservableProperty]
    private string _serverUrlInput = string.Empty;

    [ObservableProperty]
    private bool _isUpdatePromptOpen;

    [ObservableProperty]
    private bool _isUpdateMandatory;

    [ObservableProperty]
    private string _updateVersionDisplay = string.Empty;

    [ObservableProperty]
    private string _updateNotesAr = string.Empty;

    [ObservableProperty]
    private int _updateDownloadPercent;

    [ObservableProperty]
    private bool _isDownloadingUpdate;

    [ObservableProperty]
    private string _currentVersionDisplay = "2.2.0";

    public LoginViewModel(
        ITarasolApiClient api,
        ISessionContext session,
        IBrandingService? branding = null,
        ClientUpdateCoordinator? updater = null,
        AppConfiguration? config = null)
    {
        _api = api;
        _session = session;
        _branding = branding;
        _updater = updater;
        _config = config;
        _activeHijriYear = session.ActiveHijriYear;
        _serverUrlInput = config?.ApiBaseUrl ?? AppConfiguration.DefaultApiBaseUrl;
        _currentVersionDisplay = updater?.CurrentVersion ?? "2.2.0";
        ApplyBrandingSnapshot();
    }

    public bool IsLockedOut => LockoutRemainingSeconds > 0;
    public string LockoutCountdownDisplay => LockoutRemainingSeconds > 0
        ? $"الحساب مقفل مؤقتاً — المتبقي {TimeSpan.FromSeconds(LockoutRemainingSeconds):mm\\:ss}"
        : string.Empty;

    public event EventHandler? LoginSucceeded;
    public event EventHandler? ServerUrlSaved;

    partial void OnNewPasswordChanged(string value)
    {
        var (score, label) = ClientPolicyHelper.EvaluatePasswordStrength(value);
        PasswordStrengthScore = score;
        PasswordStrengthLabel = label;
    }

    [RelayCommand]
    public async Task InitializeAsync()
    {
        var healthy = await _api.CheckHealthAsync();
        IsServerOnline = healthy;
        ServerStatusText = healthy
            ? "الخادم المركزي جاهز — اتصال مشفّر"
            : "تعذر الوصول للخادم المركزي حالياً";
        if (healthy && _branding is not null)
        {
            await _branding.RefreshAsync();
            ApplyBrandingSnapshot();
        }
        if (healthy && _updater is not null)
        {
            var eval = await _updater.CheckForUpdatesAsync(respectDeferral: true);
            if (eval is { HasActionableUpdate: true })
            {
                IsUpdateMandatory = eval.IsMandatory;
                UpdateVersionDisplay = $"{eval.CurrentVersion} ← {eval.TargetVersion}";
                UpdateNotesAr = eval.ReleaseNotesAr;
                IsUpdatePromptOpen = true;
            }
        }
    }

    [RelayCommand]
    private void ToggleServerSettings()
    {
        ClearMessages();
        if (!IsServerSettingsOpen && _config is not null)
        {
            ServerUrlInput = _config.ApiBaseUrl;
        }
        IsServerSettingsOpen = !IsServerSettingsOpen;
    }

    [RelayCommand]
    private void SaveServerUrl()
    {
        ClearMessages();
        if (!AppConfiguration.IsValidServerUrl(ServerUrlInput, out var normalized))
        {
            ErrorMessage = "يرجى إدخال رابط خادم صحيح يبدأ بـ https:// أو http:// (مثال: https://tarasol.local).";
            return;
        }
        try
        {
            AppConfiguration.SaveApiBaseUrl(normalized);
            IsServerSettingsOpen = false;
            SuccessMessage = "تم حفظ عنوان الخادم بنجاح وسيُحتفظ به بعد أي تحديث.";
            ServerUrlSaved?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            ErrorMessage = $"تعذر حفظ عنوان الخادم: {ex.Message}";
        }
    }

    [RelayCommand]
    private void DeferUpdate()
    {
        if (IsUpdateMandatory) return;
        _updater?.DeferOptionalUpdate();
        IsUpdatePromptOpen = false;
    }

    [RelayCommand]
    private async Task ApplyUpdateNowAsync()
    {
        if (_updater is null) return;
        if (!_updater.IsUpdateEngineReady)
        {
            ErrorMessage = "هذا التشغيل يعمل خارج حزمة التثبيت Velopack — لتطبيق التحديث التلقائي شغّل التطبيق المثبّت.";
            return;
        }

        ClearMessages();
        IsDownloadingUpdate = true;
        UpdateDownloadPercent = 0;
        try
        {
            var progress = new Progress<int>(p => UpdateDownloadPercent = p);
            await _updater.DownloadAndApplyAsync(hasUnsavedWork: false, progress);
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
        }
        finally
        {
            IsDownloadingUpdate = false;
        }
    }

    private void ApplyBrandingSnapshot()
    {
        if (_branding is null) return;
        var b = _branding.Current;
        AuthorityTitleAr = b.AuthorityNameAr;
        BrandingHeadline = $"{b.CountryHeaderLine1} · {b.AuthorityNameAr}";
        CustomLogoSource = _branding.CustomLogoImage;
    }

    [RelayCommand]
    private void TogglePasswordVisibility()
    {
        IsPasswordVisible = !IsPasswordVisible;
    }

    [RelayCommand]
    private async Task SignInAsync()
    {
        if (IsUpdateMandatory && IsUpdatePromptOpen)
        {
            ErrorMessage = "يلزم تحديث التطبيق إلى الإصدار المطلوب قبل تسجيل الدخول.";
            return;
        }
        if (IsLockedOut)
        {
            ErrorMessage = LockoutCountdownDisplay;
            return;
        }

        if (string.IsNullOrWhiteSpace(Username) || string.IsNullOrWhiteSpace(Password))
        {
            ErrorMessage = "يرجى إدخال اسم المستخدم النصي وكلمة المرور.";
            return;
        }

        ClearMessages();
        IsBusy = true;
        try
        {
            var resp = await _api.LoginAsync(Username.Trim(), Password);
            if (resp.User.IsAdminApp)
            {
                await _api.LogoutAsync();
                ErrorMessage = "حساب مدير تقنية المعلومات مخصص لبوابة الإدارة الشبكية فقط ولا يُستخدم في تطبيق الموظفين.";
                return;
            }

            ActiveHijriYear = _session.ActiveHijriYear;

            if (resp.User.MustChangePassword)
            {
                IsForceChangePasswordMode = true;
                SuccessMessage = "يرجى تعيين كلمة مرور جديدة قبل المتابعة لأول مرة (BR-01).";
                return;
            }

            LoginSucceeded?.Invoke(this, EventArgs.Empty);
        }
        catch (TarasolApiException apiEx)
        {
            if (apiEx.StatusCode == HttpStatusCode.Locked)
            {
                StartLockoutCountdown(apiEx.RetryAfterSeconds ?? 900);
            }
            ErrorMessage = apiEx.Message;
        }
        catch (Exception ex)
        {
            ErrorMessage = $"تعذر الاتصال بالخادم: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task CompleteForcedPasswordChangeAsync()
    {
        if (NewPassword != ConfirmPassword)
        {
            ErrorMessage = "كلمتا المرور غير متطابقتين.";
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
            await _api.ChangePasswordAsync(Password, NewPassword);
        });

        if (ok)
        {
            IsForceChangePasswordMode = false;
            Password = NewPassword;
            NewPassword = string.Empty;
            ConfirmPassword = string.Empty;
            LoginSucceeded?.Invoke(this, EventArgs.Empty);
        }
    }

    private void StartLockoutCountdown(int seconds)
    {
        LockoutRemainingSeconds = Math.Max(1, seconds);
        OnPropertyChanged(nameof(IsLockedOut));
        OnPropertyChanged(nameof(LockoutCountdownDisplay));

        _lockTimer?.Stop();
        _lockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _lockTimer.Tick += (_, _) =>
        {
            if (LockoutRemainingSeconds > 0)
            {
                LockoutRemainingSeconds--;
                OnPropertyChanged(nameof(IsLockedOut));
                OnPropertyChanged(nameof(LockoutCountdownDisplay));
            }
            else
            {
                _lockTimer?.Stop();
            }
        };
        _lockTimer.Start();
    }
}
