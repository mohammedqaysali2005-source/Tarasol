using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tarasol.Desktop.Wpf.Api;
using Tarasol.Desktop.Wpf.Services;

namespace Tarasol.Desktop.Wpf.ViewModels;

public sealed record NavGroupDefinition(string Title, IReadOnlyList<NavItemViewModel> Items);

public sealed partial class NavItemViewModel : ObservableObject
{
    public NavItemViewModel(AppScreenKey key, string groupName, string title, string iconResourceKey, string? requiredPermission = null, CorrespondenceDirection? presetDirection = null, bool isCreateNewAction = false)
    {
        Key = key;
        GroupName = groupName;
        Title = title;
        IconResourceKey = iconResourceKey;
        RequiredPermission = requiredPermission;
        PresetDirection = presetDirection;
        IsCreateNewAction = isCreateNewAction;
    }

    public AppScreenKey Key { get; }
    public string GroupName { get; }
    public string Title { get; }
    public string IconResourceKey { get; }
    public string? RequiredPermission { get; }
    public CorrespondenceDirection? PresetDirection { get; }
    public bool IsCreateNewAction { get; }

    [ObservableProperty]
    private bool _isActive;

    [ObservableProperty]
    private int _badgeCount;
}

public sealed class FeatureScreenPlaceholderViewModel : ViewModelBase
{
    public FeatureScreenPlaceholderViewModel(string titleAr, string descriptionAr)
    {
        TitleAr = titleAr;
        DescriptionAr = descriptionAr;
    }

    public string TitleAr { get; }
    public string DescriptionAr { get; }
}

/// <summary>
/// SCR-03 Employee Application Shell orchestrating RTL navigation, SignalR live counters, and server clock bar.
/// </summary>
public sealed partial class MainShellViewModel : ViewModelBase
{
    private readonly ITarasolApiClient _api;
    private readonly ISessionContext _session;
    private readonly IRealtimeNotificationService _realtime;
    private readonly IBrandingService? _branding;
    private readonly ClientUpdateCoordinator? _updater;
    private readonly DispatcherTimer _clockTimer;
    private DispatcherTimer? _updateTimer;

    public DashboardViewModel DashboardVm { get; }
    public NotificationsViewModel NotificationsVm { get; }
    public CorrespondenceListViewModel ListVm { get; }
    public CorrespondenceCardViewModel CardVm { get; }
    public LetterEditorViewModel LetterEditorVm { get; }
    public ProfileViewModel ProfileVm { get; }
    public ScannerStagingViewModel ScannerStagingVm { get; }
    public ReferralsInboxViewModel ReferralsInboxVm { get; }
    public RoutingDispatchViewModel RoutingDispatchVm { get; }
    public CorrespondenceTimelineViewModel TimelineVm { get; }
    public DirectoryViewModel DirectoryVm { get; }
    public ArchiveBoxesViewModel ArchiveBoxesVm { get; }
    public DocumentViewerViewModel DocumentViewerVm { get; }
    public ReportsHubViewModel ReportsHubVm { get; }
    public BarcodeDeliveryViewModel BarcodeDeliveryVm { get; }
    public ExecutiveKpiViewModel ExecutiveKpiVm { get; }

    [ObservableProperty]
    private object? _currentScreenViewModel;

    [ObservableProperty]
    private AppScreenKey _activeScreenKey = AppScreenKey.Dashboard;

    [ObservableProperty]
    private bool _isSidebarCollapsed;

    [ObservableProperty]
    private bool _isRoutingModalOpen;

    [ObservableProperty]
    private bool _isScannerModalOpen;

    [ObservableProperty]
    private bool _isTimelineModalOpen;

    [ObservableProperty]
    private string _serverClockDisplay = "00:00:00";

    [ObservableProperty]
    private string _serverGregorianDateDisplay = string.Empty;

    [ObservableProperty]
    private string _serverHijriDateDisplay = string.Empty;

    [ObservableProperty]
    private short _activeHijriYear = 1448;

    [ObservableProperty]
    private int _unreadNotificationsCount;

    [ObservableProperty]
    private int _assignedToMeUnreadCount;

    [ObservableProperty]
    private bool _isRealtimeConnected;

    [ObservableProperty]
    private string? _liveToastText;

    [ObservableProperty]
    private bool _isNewMenuOpen;

    [ObservableProperty]
    private bool _isBellOpen;

    [ObservableProperty]
    private bool _isUserMenuOpen;

    [ObservableProperty]
    private bool _isQuickCommandOpen;

    [ObservableProperty]
    private string _quickCommandQuery = string.Empty;

    [ObservableProperty]
    private bool _isShortcutsHelpOpen;

    [ObservableProperty]
    private string _windowBrandTitle = "تراسل — المنظومة المؤسسية للمراسلات";

    [ObservableProperty]
    private System.Windows.Media.ImageSource? _customLogoSource;

    [ObservableProperty]
    private bool _isUpdatePromptOpen;

    [ObservableProperty]
    private bool _isUpdateMandatory;

    [ObservableProperty]
    private bool _isMandatoryUpdateDeferredByUnsavedWork;

    [ObservableProperty]
    private string _updateVersionDisplay = string.Empty;

    [ObservableProperty]
    private string _updateNotesAr = string.Empty;

    [ObservableProperty]
    private int _updateDownloadPercent;

    [ObservableProperty]
    private bool _isDownloadingUpdate;

    [ObservableProperty]
    private string _updateStatusMessage = string.Empty;

    [ObservableProperty]
    private string _currentVersionDisplay = "2.2.0";

    public bool HasUnsavedWork =>
        CardVm.IsDirty || LetterEditorVm.HasUnsavedChanges || ScannerStagingVm.HasUnsavedPages;

    public ObservableCollection<NavGroupDefinition> NavigationGroups { get; } = [];
    public ObservableCollection<NavItemViewModel> FilteredQuickCommands { get; } = [];
    public ObservableCollection<NotificationDto> RecentBellNotifications { get; } = [];

    private readonly List<NavItemViewModel> _allNavItems = [];

    // Phase 9 hook delegates (allows Phase 9 to inject real VMs cleanly without rewriting shell logic)
    private readonly Dictionary<AppScreenKey, Func<object?>> _phase9Factories = [];

    public MainShellViewModel(
        ITarasolApiClient api,
        ISessionContext session,
        IRealtimeNotificationService realtime,
        DashboardViewModel dashboardVm,
        NotificationsViewModel notificationsVm,
        CorrespondenceListViewModel listVm,
        CorrespondenceCardViewModel cardVm,
        LetterEditorViewModel letterEditorVm,
        ProfileViewModel profileVm,
        ScannerStagingViewModel scannerStagingVm,
        ReferralsInboxViewModel referralsInboxVm,
        RoutingDispatchViewModel routingDispatchVm,
        DirectoryViewModel directoryVm,
        ArchiveBoxesViewModel archiveBoxesVm,
        DocumentViewerViewModel documentViewerVm,
        ReportsHubViewModel reportsHubVm,
        BarcodeDeliveryViewModel barcodeDeliveryVm,
        ExecutiveKpiViewModel executiveKpiVm,
        IBrandingService? branding = null,
        CorrespondenceTimelineViewModel? timelineVm = null,
        ClientUpdateCoordinator? updater = null)
    {
        _api = api;
        _session = session;
        _realtime = realtime;
        _branding = branding;
        _updater = updater;
        _currentVersionDisplay = updater?.CurrentVersion ?? "2.2.0";
        ApplyBrandingSnapshot();
        DashboardVm = dashboardVm;
        NotificationsVm = notificationsVm;
        ListVm = listVm;
        CardVm = cardVm;
        LetterEditorVm = letterEditorVm;
        ProfileVm = profileVm;
        ScannerStagingVm = scannerStagingVm;
        ReferralsInboxVm = referralsInboxVm;
        RoutingDispatchVm = routingDispatchVm;
        TimelineVm = timelineVm ?? new CorrespondenceTimelineViewModel(api);
        DirectoryVm = directoryVm;
        ArchiveBoxesVm = archiveBoxesVm;
        DocumentViewerVm = documentViewerVm;
        ReportsHubVm = reportsHubVm;
        BarcodeDeliveryVm = barcodeDeliveryVm;
        ExecutiveKpiVm = executiveKpiVm;

        WireChildEvents();

        _clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _clockTimer.Tick += (_, _) => RefreshServerClockLabels();
    }

    public double SidebarWidth => IsSidebarCollapsed ? 72d : 252d;
    public string UserDisplayName => _session.CurrentUser?.FullNameAr ?? "الموظف";
    public string UserRoleAndDepartment => _session.CurrentUser is null
        ? string.Empty
        : $"{_session.CurrentUser.RoleNameAr} · {_session.CurrentUser.DepartmentNameAr}";
    public string UserRlsScopeFooter => _session.CurrentUser?.RlsScopeLevel switch
    {
        1 => "نطاق العرض: القسم فقط",
        2 => "نطاق العرض: الإدارة",
        3 => "نطاق العرض: الإدارة والأقسام التابعة",
        4 => "نطاق العرض: على مستوى الجهة",
        _ => "نطاق العرض: مخصص"
    };

    public event EventHandler? LoggedOut;

    public void RegisterPhase9Screen(AppScreenKey key, Func<object> factory)
    {
        _phase9Factories[key] = factory;
    }

    partial void OnQuickCommandQueryChanged(string value) => RebuildQuickCommandFilter();

    public async Task InitializeShellAsync()
    {
        BuildNavigationGroups();
        RefreshServerClockLabels();
        _clockTimer.Start();

        await _realtime.StartAsync();
        IsRealtimeConnected = _realtime.IsConnected;

        OnPropertyChanged(nameof(UserDisplayName));
        OnPropertyChanged(nameof(UserRoleAndDepartment));
        OnPropertyChanged(nameof(UserRlsScopeFooter));
        ActiveHijriYear = _session.ActiveHijriYear;

        if (_branding is not null)
        {
            await _branding.RefreshAsync();
            ApplyBrandingSnapshot();
        }

        await NavigateToNavItemAsync(_allNavItems.First(i => i.Key == AppScreenKey.Dashboard));
        await RefreshBellAndCountsAsync();

        if (_updater is not null)
        {
            await CheckUpdatesSafeAsync(respectDeferral: true);
            var interval = _updater.CurrentResult?.CheckInterval ?? TimeSpan.FromMinutes(60);
            _updateTimer?.Stop();
            _updateTimer = new DispatcherTimer { Interval = interval };
            _updateTimer.Tick += async (_, _) => await CheckUpdatesSafeAsync(respectDeferral: true);
            _updateTimer.Start();
        }
    }

    [RelayCommand]
    private async Task CheckUpdatesNowAsync()
    {
        UpdateStatusMessage = string.Empty;
        await CheckUpdatesSafeAsync(respectDeferral: false, showUpToDateNotice: true);
    }

    private async Task CheckUpdatesSafeAsync(bool respectDeferral, bool showUpToDateNotice = false)
    {
        if (_updater is null) return;
        try
        {
            var eval = await _updater.CheckForUpdatesAsync(respectDeferral);
            if (eval is null)
            {
                if (showUpToDateNotice) UpdateStatusMessage = "تعذر الاتصال بخادم سياسة التحديثات حالياً.";
                return;
            }

            if (!eval.HasActionableUpdate)
            {
                IsMandatoryUpdateDeferredByUnsavedWork = false;
                if (showUpToDateNotice) UpdateStatusMessage = eval.MessageAr;
                return;
            }

            IsUpdateMandatory = eval.IsMandatory;
            UpdateVersionDisplay = $"{eval.CurrentVersion} ← {eval.TargetVersion}";
            UpdateNotesAr = eval.ReleaseNotesAr;
            UpdateStatusMessage = eval.MessageAr;

            if (eval.IsMandatory && HasUnsavedWork)
            {
                // Never force-close while the employee has unsaved work!
                IsMandatoryUpdateDeferredByUnsavedWork = true;
                IsUpdatePromptOpen = false;
            }
            else if (!respectDeferral || eval.IsMandatory || !_updater.IsDeferredThisSession)
            {
                IsMandatoryUpdateDeferredByUnsavedWork = false;
                IsUpdatePromptOpen = true;
            }
        }
        catch
        {
            if (showUpToDateNotice) UpdateStatusMessage = "تعذر التحقق من التحديثات حالياً.";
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
    private void OpenDeferredMandatoryUpdate()
    {
        IsMandatoryUpdateDeferredByUnsavedWork = false;
        IsUpdatePromptOpen = true;
    }

    [RelayCommand]
    private async Task ApplyUpdateNowAsync()
    {
        if (_updater is null) return;
        if (HasUnsavedWork)
        {
            IsMandatoryUpdateDeferredByUnsavedWork = IsUpdateMandatory;
            IsUpdatePromptOpen = false;
            UpdateStatusMessage = "لا يمكن إغلاق التطبيق للتحديث أثناء وجود عمل غير محفوظ. يرجى حفظ عملك أو إغلاق المسودة أولاً.";
            LiveToastText = UpdateStatusMessage;
            return;
        }
        if (!_updater.IsUpdateEngineReady)
        {
            UpdateStatusMessage = "هذا التشغيل يعمل خارج حزمة التثبيت Velopack — لتطبيق التحديث التلقائي شغّل التطبيق المثبّت.";
            return;
        }

        IsDownloadingUpdate = true;
        UpdateDownloadPercent = 0;
        try
        {
            var progress = new Progress<int>(p => UpdateDownloadPercent = p);
            await _updater.DownloadAndApplyAsync(HasUnsavedWork, progress);
        }
        catch (Exception ex)
        {
            UpdateStatusMessage = ex.Message;
        }
        finally
        {
            IsDownloadingUpdate = false;
        }
    }

    private void ApplyBrandingSnapshot()
    {
        if (_branding is null) return;
        WindowBrandTitle = $"تراسل — {_branding.Current.AuthorityNameAr}";
        CustomLogoSource = _branding.CustomLogoImage;
    }

    public async Task ShutdownShellAsync()
    {
        _clockTimer.Stop();
        _updateTimer?.Stop();
        await _realtime.StopAsync();
    }

    [RelayCommand]
    private void ToggleSidebar()
    {
        IsSidebarCollapsed = !IsSidebarCollapsed;
        OnPropertyChanged(nameof(SidebarWidth));
    }

    [RelayCommand]
    private void ToggleNewMenu() => IsNewMenuOpen = !IsNewMenuOpen;

    [RelayCommand]
    private void ToggleBell() => IsBellOpen = !IsBellOpen;

    [RelayCommand]
    private void ToggleUserMenu() => IsUserMenuOpen = !IsUserMenuOpen;

    [RelayCommand]
    private void OpenQuickCommand()
    {
        QuickCommandQuery = string.Empty;
        RebuildQuickCommandFilter();
        IsQuickCommandOpen = true;
    }

    [RelayCommand]
    private void CloseQuickCommand() => IsQuickCommandOpen = false;

    [RelayCommand]
    private void ToggleShortcutsHelp() => IsShortcutsHelpOpen = !IsShortcutsHelpOpen;

    [RelayCommand]
    private async Task ExecuteNewCorrespondenceAsync(CorrespondenceDirection direction)
    {
        IsNewMenuOpen = false;
        SetActiveNav(AppScreenKey.CorrespondenceCard, direction, true);
        CurrentScreenViewModel = CardVm;
        await CardVm.InitializeCreateAsync(direction);
    }

    [RelayCommand]
    private async Task NavigateToNavItemAsync(NavItemViewModel? nav)
    {
        if (nav is null) return;
        IsQuickCommandOpen = false;
        IsBellOpen = false;
        IsUserMenuOpen = false;

        if (nav.IsCreateNewAction && nav.PresetDirection.HasValue)
        {
            await ExecuteNewCorrespondenceAsync(nav.PresetDirection.Value);
            return;
        }

        await NavigateToScreenAsync(nav.Key);
    }

    [RelayCommand]
    public async Task NavigateToScreenAsync(AppScreenKey key)
    {
        ActiveScreenKey = key;
        SetActiveNav(key);

        if (_phase9Factories.TryGetValue(key, out var factory))
        {
            CurrentScreenViewModel = factory();
            return;
        }

        switch (key)
        {
            case AppScreenKey.Dashboard:
                CurrentScreenViewModel = DashboardVm;
                await DashboardVm.LoadAsync();
                break;

            case AppScreenKey.Notifications:
                CurrentScreenViewModel = NotificationsVm;
                await NotificationsVm.LoadAsync();
                break;

            case AppScreenKey.InboundRegister:
                CurrentScreenViewModel = ListVm;
                await ListVm.ConfigureAndLoadAsync(CorrespondenceDirection.Inbound);
                break;

            case AppScreenKey.OutboundRegister:
                CurrentScreenViewModel = ListVm;
                await ListVm.ConfigureAndLoadAsync(CorrespondenceDirection.Outbound);
                break;

            case AppScreenKey.InternalMemos:
                CurrentScreenViewModel = ListVm;
                await ListVm.ConfigureAndLoadAsync(CorrespondenceDirection.Internal);
                break;

            case AppScreenKey.OverdueSla:
                CurrentScreenViewModel = ListVm;
                await ListVm.ConfigureAndLoadAsync(null, overdueOnly: true);
                break;

            case AppScreenKey.GlobalSearch:
                CurrentScreenViewModel = ListVm;
                await ListVm.ConfigureAndLoadAsync(null);
                break;

            case AppScreenKey.CorrespondenceCard:
                CurrentScreenViewModel = CardVm;
                await CardVm.InitializeCreateAsync(CorrespondenceDirection.Inbound);
                break;

            case AppScreenKey.LetterEditor:
                CurrentScreenViewModel = LetterEditorVm;
                await LetterEditorVm.LoadAsync();
                break;

            case AppScreenKey.Profile:
                CurrentScreenViewModel = ProfileVm;
                ProfileVm.SyncFromSession();
                await ProfileVm.LoadAsync();
                break;

            case AppScreenKey.ScannerStaging:
                if (CardVm.CorrespondenceId.HasValue)
                {
                    await OpenScannerModalAsync(CardVm.CorrespondenceId.Value, CardVm.RegistryNumberDisplay);
                }
                break;

            case AppScreenKey.ReferralsInbox:
                CurrentScreenViewModel = ReferralsInboxVm;
                await ReferralsInboxVm.LoadAsync();
                break;

            case AppScreenKey.Directory:
                CurrentScreenViewModel = DirectoryVm;
                await DirectoryVm.LoadAsync();
                break;

            case AppScreenKey.ArchiveBoxes:
                CurrentScreenViewModel = ArchiveBoxesVm;
                await ArchiveBoxesVm.LoadAsync();
                break;

            case AppScreenKey.DocumentViewer:
                CurrentScreenViewModel = DocumentViewerVm;
                await DocumentViewerVm.LoadAsync();
                break;

            case AppScreenKey.ReportsHub:
                CurrentScreenViewModel = ReportsHubVm;
                await ReportsHubVm.LoadAsync();
                break;

            case AppScreenKey.BarcodeDelivery:
                CurrentScreenViewModel = BarcodeDeliveryVm;
                await BarcodeDeliveryVm.LoadAsync();
                break;

            case AppScreenKey.ExecutiveKpi:
                CurrentScreenViewModel = ExecutiveKpiVm;
                await ExecutiveKpiVm.LoadAsync();
                break;

            default:
                CurrentScreenViewModel = DashboardVm;
                await DashboardVm.LoadAsync();
                break;
        }
    }

    [RelayCommand]
    private async Task OpenProfileAsync()
    {
        IsUserMenuOpen = false;
        await NavigateToScreenAsync(AppScreenKey.Profile);
    }

    [RelayCommand]
    private async Task SignOutAsync()
    {
        IsUserMenuOpen = false;
        await ShutdownShellAsync();
        await _api.LogoutAsync();
        LoggedOut?.Invoke(this, EventArgs.Empty);
    }

    private void WireChildEvents()
    {
        _realtime.EventAlertReceived += (_, msg) =>
        {
            Application.Current?.Dispatcher.InvokeAsync(async () =>
            {
                LiveToastText = msg;
                await RefreshBellAndCountsAsync();
                await Task.Delay(5000);
                if (LiveToastText == msg) LiveToastText = null;
            });
        };

        _realtime.CountsRefreshRequested += (_, _) =>
        {
            Application.Current?.Dispatcher.InvokeAsync(RefreshBellAndCountsAsync);
        };

        _realtime.BrandingUpdatedReceived += (_, _) =>
        {
            Application.Current?.Dispatcher.InvokeAsync(async () =>
            {
                if (_branding is not null)
                {
                    await _branding.RefreshAsync();
                    ApplyBrandingSnapshot();
                }
            });
        };

        _session.SessionTerminated += (_, reason) =>
        {
            Application.Current?.Dispatcher.InvokeAsync(async () =>
            {
                await ShutdownShellAsync();
                MessageBox.Show(reason, "تنبيه الجلسة — نظام تراسل", MessageBoxButton.OK, MessageBoxImage.Warning);
                LoggedOut?.Invoke(this, EventArgs.Empty);
            });
        };

        DashboardVm.NavigateRequested += async (_, screen) => await NavigateToScreenAsync(screen);
        DashboardVm.FilteredNavigateRequested += async (_, args) =>
        {
            if (args.Screen == AppScreenKey.ReferralsInbox)
            {
                var isUnreadOnly = string.Equals(args.QueueFilter, "AssignedToMeUnread", StringComparison.OrdinalIgnoreCase);
                ReferralsInboxVm.ActiveQueue = isUnreadOnly
                    ? "AssignedToMe"
                    : (string.IsNullOrWhiteSpace(args.QueueFilter) ? "AssignedToMe" : args.QueueFilter);
                ReferralsInboxVm.UnreadOnly = isUnreadOnly;
                ReferralsInboxVm.OverdueOnly = args.OverdueOnly == true;
            }
            await NavigateToScreenAsync(args.Screen);
            if (args.Screen == AppScreenKey.OverdueSla && args.OverdueOnly.HasValue)
            {
                ListVm.OverdueOnly = args.OverdueOnly.Value;
                await ListVm.ConfigureAndLoadAsync(null, overdueOnly: args.OverdueOnly.Value);
            }
        };
        DashboardVm.NewCorrespondenceRequested += async (_, dir) => await ExecuteNewCorrespondenceAsync(dir);
        DashboardVm.OpenCorrespondenceRequested += async (_, id) => await OpenCorrespondenceDetailAsync(id);

        NotificationsVm.OpenCorrespondenceRequested += async (_, id) => await OpenCorrespondenceDetailAsync(id);

        ListVm.OpenDetailRequested += async (_, id) => await OpenCorrespondenceDetailAsync(id);
        ListVm.CreateRequested += async (_, dir) => await ExecuteNewCorrespondenceAsync(dir);

        CardVm.BackRequested += async (_, _) => await NavigateToScreenAsync(AppScreenKey.InboundRegister);
        CardVm.OpenBarcodeRequested += async (_, corrId) =>
        {
            SetActiveNav(AppScreenKey.BarcodeDelivery);
            CurrentScreenViewModel = BarcodeDeliveryVm;
            await BarcodeDeliveryVm.LoadAsync(corrId);
        };
        CardVm.OpenScannerRequested += async (_, corrId) =>
        {
            if (corrId.HasValue && corrId.Value != Guid.Empty)
            {
                await OpenScannerModalAsync(corrId.Value, CardVm.RegistryNumberDisplay);
            }
        };
        ScannerStagingVm.CloseRequested += (_, _) => IsScannerModalOpen = false;
        ScannerStagingVm.PagesSaved += async (_, corrId) =>
        {
            IsScannerModalOpen = false;
            if (CurrentScreenViewModel == CardVm && CardVm.CorrespondenceId == corrId)
            {
                await CardVm.LoadExistingAsync(corrId);
                CardVm.SelectedTabIndex = 1; // Return straight to Tab 2 (Attachments)
            }
        };
        CardVm.CreateLinkedReplyRequested += async (_, args) =>
        {
            SetActiveNav(AppScreenKey.CorrespondenceCard, args.Direction, true);
            CurrentScreenViewModel = CardVm;
            await CardVm.InitializeCreateAsync(args.Direction, args.RelatedId, args.SubjectHint);
        };

        ReferralsInboxVm.OpenCardRequested += async (_, id) => await OpenCorrespondenceDetailAsync(id);
        ReferralsInboxVm.OpenTimelineRequested += async (_, id) => await OpenTimelineModalAsync(id);
        ReferralsInboxVm.OpenRoutingDispatchRequested += async (_, args) =>
        {
            await OpenRoutingModalAsync(args);
        };
        CardVm.OpenRoutingModalRequested += async (_, args) =>
        {
            await OpenRoutingModalAsync(args);
        };
        CardVm.OpenTimelineRequested += async (_, id) => await OpenTimelineModalAsync(id);
        TimelineVm.CloseRequested += (_, _) => IsTimelineModalOpen = false;
        TimelineVm.OpenRoutingRequested += async (_, args) =>
        {
            IsTimelineModalOpen = false;
            await OpenRoutingModalAsync(args);
        };
        RoutingDispatchVm.CloseRequested += (_, _) => IsRoutingModalOpen = false;
        RoutingDispatchVm.BatchDispatched += async (_, corrId) =>
        {
            IsRoutingModalOpen = false;
            await RefreshBellAndCountsAsync();
            if (CurrentScreenViewModel == CardVm && CardVm.CorrespondenceId == corrId)
            {
                await CardVm.LoadExistingAsync(corrId);
            }
            else if (CurrentScreenViewModel == ReferralsInboxVm)
            {
                await ReferralsInboxVm.LoadAsync();
            }
        };

        _session.MustChangePasswordDetected += (_, _) =>
        {
            Application.Current?.Dispatcher.InvokeAsync(async () =>
            {
                SetActiveNav(AppScreenKey.Profile);
                CurrentScreenViewModel = ProfileVm;
                ProfileVm.SelectedTabIndex = 1;
                ProfileVm.ErrorMessage = "مطلوب تغيير كلمة المرور قبل متابعة العمل.";
                await ProfileVm.LoadAsync();
            });
        };

        ArchiveBoxesVm.OpenDocumentViewerForCorrespondenceRequested += async (_, corrId) =>
        {
            SetActiveNav(AppScreenKey.DocumentViewer);
            CurrentScreenViewModel = DocumentViewerVm;
            await DocumentViewerVm.LoadAsync(corrId);
        };

        CardVm.OpenAttachmentInViewerRequested += async (_, args) =>
        {
            SetActiveNav(AppScreenKey.DocumentViewer);
            CurrentScreenViewModel = DocumentViewerVm;
            await DocumentViewerVm.LoadAttachmentAsync(args.CorrespondenceId, args.AttachmentId);
        };

        CardVm.OpenSignedPdfInViewerRequested += async (_, args) =>
        {
            SetActiveNav(AppScreenKey.DocumentViewer);
            CurrentScreenViewModel = DocumentViewerVm;
            await DocumentViewerVm.LoadSignedPdfAsync(args.SignatureId, args.Title, args.CorrespondenceId);
        };

        LetterEditorVm.OpenSignedPdfInViewerRequested += async (_, args) =>
        {
            SetActiveNav(AppScreenKey.DocumentViewer);
            CurrentScreenViewModel = DocumentViewerVm;
            await DocumentViewerVm.LoadSignedPdfAsync(args.SignatureId, args.Title, args.CorrespondenceId);
        };
    }

    public async Task OpenRoutingModalAsync(OpenRoutingModalArgs args)
    {
        IsRoutingModalOpen = true;
        await RoutingDispatchVm.OpenForCorrespondenceAsync(
            args.CorrespondenceId, args.RegistryNumber, args.Subject, args.IsRoutingLocked, args.LockReason, args.Mode, args.ParentRoutingId);
    }

    public async Task OpenTimelineModalAsync(Guid correspondenceId)
    {
        IsTimelineModalOpen = true;
        await TimelineVm.LoadAsync(correspondenceId);
    }

    public async Task OpenScannerModalAsync(Guid correspondenceId, string registryNumber)
    {
        IsScannerModalOpen = true;
        await ScannerStagingVm.OpenForCorrespondenceAsync(correspondenceId, registryNumber);
    }

    public async Task OpenCorrespondenceDetailAsync(Guid id)
    {
        SetActiveNav(AppScreenKey.CorrespondenceCard);
        CurrentScreenViewModel = CardVm;
        await CardVm.LoadExistingAsync(id);
    }

    private async Task RefreshBellAndCountsAsync()
    {
        try
        {
            var counts = await _api.GetQueueCountsAsync();
            UnreadNotificationsCount = counts.UnreadNotifications;
            AssignedToMeUnreadCount = counts.AssignedToMeUnread;

            foreach (var item in _allNavItems)
            {
                item.BadgeCount = item.Key switch
                {
                    AppScreenKey.Notifications => counts.UnreadNotifications,
                    AppScreenKey.ReferralsInbox => counts.AssignedToMeUnread,
                    _ => 0
                };
            }

            var recent = await _api.GetNotificationsAsync(unreadOnly: true);
            RecentBellNotifications.Clear();
            foreach (var n in recent.Take(4))
            {
                RecentBellNotifications.Add(n);
            }
            IsRealtimeConnected = _realtime.IsConnected;
        }
        catch
        {
            // Silent background count refresh failure
        }
    }

    private void RefreshServerClockLabels()
    {
        var localNow = _session.CurrentServerLocalTime;
        ServerClockDisplay = localNow.ToString("HH:mm:ss");
        ServerGregorianDateDisplay = localNow.ToString("yyyy/MM/dd");
        ServerHijriDateDisplay = $"{_session.ServerHijriDate} هـ";
        ActiveHijriYear = _session.ActiveHijriYear;
    }

    private void BuildNavigationGroups()
    {
        NavigationGroups.Clear();
        _allNavItems.Clear();

        void AddGroup(string title, params NavItemViewModel[] items)
        {
            var visible = items
                .Where(i => string.IsNullOrWhiteSpace(i.RequiredPermission) || _session.HasPermission(i.RequiredPermission))
                .ToList();
            if (visible.Count == 0) return;

            _allNavItems.AddRange(visible);
            NavigationGroups.Add(new NavGroupDefinition(title, visible));
        }

        AddGroup("الرئيسية",
            new NavItemViewModel(AppScreenKey.Dashboard, "الرئيسية", "لوحة القيادة", "IconDashboard"),
            new NavItemViewModel(AppScreenKey.Notifications, "الرئيسية", "مركز الإشعارات", "IconBell"));

        AddGroup("المراسلات",
            new NavItemViewModel(AppScreenKey.InboundRegister, "المراسلات", "سجل الوارد", "IconInbox", "Inbox.Read", CorrespondenceDirection.Inbound),
            new NavItemViewModel(AppScreenKey.CorrespondenceCard, "المراسلات", "قيد وارد جديد", "IconPlus", "Correspondence.Create", CorrespondenceDirection.Inbound, isCreateNewAction: true),
            new NavItemViewModel(AppScreenKey.OutboundRegister, "المراسلات", "سجل الصادر", "IconOutbox", "Inbox.Read", CorrespondenceDirection.Outbound),
            new NavItemViewModel(AppScreenKey.CorrespondenceCard, "المراسلات", "قيد صادر جديد", "IconPlus", "Correspondence.Create", CorrespondenceDirection.Outbound, isCreateNewAction: true),
            new NavItemViewModel(AppScreenKey.InternalMemos, "المراسلات", "المراسلات الداخلية", "IconInternal", "Inbox.Read", CorrespondenceDirection.Internal),
            new NavItemViewModel(AppScreenKey.LetterEditor, "المراسلات", "محرر الخطابات", "IconReport", "Correspondence.Create"));

        AddGroup("سير العمل",
            new NavItemViewModel(AppScreenKey.ReferralsInbox, "سير العمل", "صناديق الإحالات", "IconRoute", "Inbox.Read"),
            new NavItemViewModel(AppScreenKey.OverdueSla, "سير العمل", "متابعة المتأخرات", "IconClock", "Inbox.Read"),
            new NavItemViewModel(AppScreenKey.GlobalSearch, "سير العمل", "البحث الشامل", "IconSearch", "Inbox.Read"),
            new NavItemViewModel(AppScreenKey.Directory, "سير العمل", "دليل الجهات الخارجية", "IconDirectory", "Directory.Read"));

        AddGroup("الأرشيف والمستندات",
            new NavItemViewModel(AppScreenKey.ArchiveBoxes, "الأرشيف والمستندات", "أرشيف الصناديق", "IconArchive", "Archive.Read"),
            new NavItemViewModel(AppScreenKey.DocumentViewer, "الأرشيف والمستندات", "عارض الوثائق المشفرة", "IconAttachment", "Archive.Read"));

        AddGroup("التقارير والباركود",
            new NavItemViewModel(AppScreenKey.ReportsHub, "التقارير والباركود", "بوابة التقارير (27)", "IconReport", "Reports.Read"),
            new NavItemViewModel(AppScreenKey.BarcodeDelivery, "التقارير والباركود", "الباركود والتسليم", "IconQr", "Reports.Read"),
            new NavItemViewModel(AppScreenKey.ExecutiveKpi, "التقارير والباركود", "مؤشرات الأداء والتأخر", "IconDashboard", "Reports.Read"));

        RebuildQuickCommandFilter();
    }

    private void RebuildQuickCommandFilter()
    {
        FilteredQuickCommands.Clear();
        var q = QuickCommandQuery?.Trim() ?? string.Empty;
        foreach (var item in _allNavItems)
        {
            if (string.IsNullOrWhiteSpace(q) ||
                item.Title.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                item.GroupName.Contains(q, StringComparison.OrdinalIgnoreCase))
            {
                FilteredQuickCommands.Add(item);
            }
        }
    }

    private void SetActiveNav(AppScreenKey key, CorrespondenceDirection? dir = null, bool isCreate = false)
    {
        foreach (var item in _allNavItems)
        {
            var matchKey = item.Key == key;
            if (key == AppScreenKey.CorrespondenceCard && dir.HasValue)
            {
                item.IsActive = matchKey && item.PresetDirection == dir && item.IsCreateNewAction == isCreate;
            }
            else
            {
                item.IsActive = matchKey && !item.IsCreateNewAction;
            }
        }
    }
}
