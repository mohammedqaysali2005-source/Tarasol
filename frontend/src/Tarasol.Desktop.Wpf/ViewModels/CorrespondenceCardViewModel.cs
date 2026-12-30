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
/// SCR-06 / SCR-09 / SCR-11 Unified 6-Tab Correspondence Card ViewModel (max 18 inputs on Tab 1 <= 25 limit).
/// </summary>
public sealed partial class CorrespondenceCardViewModel : ViewModelBase
{
    private readonly ITarasolApiClient _api;
    private readonly ISessionContext _session;

    [ObservableProperty]
    private int _selectedTabIndex;

    [ObservableProperty]
    private bool _isCreateMode = true;

    [ObservableProperty]
    private Guid? _correspondenceId;

    [ObservableProperty]
    private string _registryNumberDisplay = "يُعتمد ذرياً عند الحفظ";

    [ObservableProperty]
    private string _serverDateDisplay = string.Empty;

    [ObservableProperty]
    private CorrespondenceDirection _direction = CorrespondenceDirection.Inbound;

    [ObservableProperty]
    private CorrespondenceStatus _status = CorrespondenceStatus.Registered;

    [ObservableProperty]
    private PriorityLevel _priority = PriorityLevel.Normal;

    [ObservableProperty]
    private SecrecyLevel _secrecyLevel = SecrecyLevel.Public;

    [ObservableProperty]
    private string _classificationAr = "معاملة إدارية";

    [ObservableProperty]
    private string _sourceTypeAr = "جهة خارجية";

    [ObservableProperty]
    private string _subject = string.Empty;

    [ObservableProperty]
    private string? _summaryAr;

    [ObservableProperty]
    private string? _searchTags;

    [ObservableProperty]
    private Guid? _selectedExternalEntityId;

    [ObservableProperty]
    private string? _externalReferenceNumber;

    [ObservableProperty]
    private DateTime? _externalDocumentDate;

    [ObservableProperty]
    private Guid? _ownerDepartmentId;

    [ObservableProperty]
    private Guid? _ownerSectionId;

    [ObservableProperty]
    private Guid? _assignedEmployeeId;

    [ObservableProperty]
    private int? _customDueWorkdays;

    [ObservableProperty]
    private bool _needsReply = true;

    [ObservableProperty]
    private bool _isDirty;

    private bool _suppressDirtyTracking;

    [ObservableProperty]
    private bool _showAdditionalOptions;

    // Quick Add External Entity Inline Panel
    [ObservableProperty]
    private bool _isQuickAddEntityOpen;

    [ObservableProperty]
    private string _newEntityCode = string.Empty;

    [ObservableProperty]
    private string _newEntityName = string.Empty;

    [ObservableProperty]
    private string _newEntityType = "جهة حكومية";

    // Tracking / Lock / Extend SLA / Settlement
    [ObservableProperty]
    private bool _isRoutingLocked;

    [ObservableProperty]
    private string? _lockReason;

    [ObservableProperty]
    private string _lockActionReasonInput = string.Empty;

    [ObservableProperty]
    private string? _dueDateHijri;

    [ObservableProperty]
    private int _extendWorkdays = 3;

    [ObservableProperty]
    private string _extendReasonInput = string.Empty;

    [ObservableProperty]
    private bool _isDelivered;

    [ObservableProperty]
    private bool _isSettled;

    [ObservableProperty]
    private bool _canActAsHolder;

    [ObservableProperty]
    private bool _canReturn;

    [ObservableProperty]
    private bool _canAssignInternally;

    [ObservableProperty]
    private string _currentHolderSummaryAr = string.Empty;

    [ObservableProperty]
    private Guid? _activeCallerRoutingId;

    [ObservableProperty]
    private bool _isUploadPreviewModalOpen;

    [ObservableProperty]
    private string? _pendingUploadFilePath;

    [ObservableProperty]
    private string _pendingUploadFileName = string.Empty;

    [ObservableProperty]
    private string _pendingUploadSizeDisplay = string.Empty;

    [ObservableProperty]
    private BitmapImage? _pendingUploadPreviewImage;

    private byte[]? _pendingUploadPdfBytes;

    [ObservableProperty]
    private int _pendingUploadCurrentPage = 1;

    [ObservableProperty]
    private int _pendingUploadTotalPages = 1;

    [ObservableProperty]
    private bool _isPendingUploadPdf;

    public string PendingUploadPageCounterDisplay => $"صفحة {PendingUploadCurrentPage} من {PendingUploadTotalPages}";

    [ObservableProperty]
    private Guid? _relatedCorrespondenceId;

    [ObservableProperty]
    private string? _settlementNote;

    // Notes
    [ObservableProperty]
    private string _newNoteText = string.Empty;

    [ObservableProperty]
    private bool _newNoteConfidential;

    // Quick inline routing tab fields
    [ObservableProperty]
    private Guid? _routeDepartmentId;

    [ObservableProperty]
    private Guid? _routeSectionId;

    [ObservableProperty]
    private Guid? _routeEmployeeId;

    [ObservableProperty]
    private bool _routeIsPrimary = true;

    [ObservableProperty]
    private RoutingActionType _routeActionType = RoutingActionType.Forward;

    [ObservableProperty]
    private int _routeStepWorkdays = 5;

    [ObservableProperty]
    private string? _routeInstructionText;

    // Staging & Barcode
    [ObservableProperty]
    private StagingBatchDto? _selectedStagingBatch;

    [ObservableProperty]
    private BitmapImage? _qrPreviewImage;

    [ObservableProperty]
    private string? _signedQrPayload;

    // Electronic Signatures (Phase 05 PKI)
    [ObservableProperty]
    private bool _hasActiveSignatures;

    [ObservableProperty]
    private string _signatureLockBanner = string.Empty;

    [ObservableProperty]
    private bool _isAttachSignModalOpen;

    [ObservableProperty]
    private CorrespondenceAttachmentDto? _attachmentToSign;

    [ObservableProperty]
    private string _attachSigningPin = string.Empty;

    [ObservableProperty]
    private bool _attachIncludeStamp = true;

    [ObservableProperty]
    private AvailableDelegationDto? _attachSelectedDelegation;

    [ObservableProperty]
    private bool _isReissueModalOpen;

    [ObservableProperty]
    private string _reissueReasonInput = string.Empty;

    // Scoped Manager Notification (Phase 06 BR-COMM-SCOPE)
    [ObservableProperty]
    private AllowedNotifyPeerDto? _selectedNotifyPeer;

    [ObservableProperty]
    private string _scopedNotificationText = string.Empty;

    // Multi-Recipient Outbound (Phase 06)
    [ObservableProperty]
    private ExternalEntityDto? _selectedCcEntityToAdd;

    public ObservableCollection<DepartmentDto> Departments { get; } = [];
    public ObservableCollection<SectionDto> OwnerSections { get; } = [];
    public ObservableCollection<EmployeeDto> OwnerEmployees { get; } = [];
    public ObservableCollection<SectionDto> RouteSections { get; } = [];
    public ObservableCollection<EmployeeDto> RouteEmployees { get; } = [];
    public ObservableCollection<ExternalEntityDto> ExternalEntities { get; } = [];
    public ObservableCollection<string> ClassificationOptions { get; } = ["معاملة إدارية", "مذكرة رسمية", "عقد / وثيقة", "شكوى / تظلم", "تعميم"];
    public ObservableCollection<string> SourceTypeOptions { get; } = ["جهة خارجية", "داخلي بين الإدارات", "مواطن / مستفيد"];
    public ObservableCollection<string> LockReasonOptions { get; } = ["قيد المراجعة النهائية", "بانتظار توقيع رئيس الجهة", "مراجعة الشؤون القانونية"];

    public ObservableCollection<CorrespondenceAttachmentDto> Attachments { get; } = [];
    public ObservableCollection<CorrespondenceRoutingDto> Routings { get; } = [];
    public ObservableCollection<CorrespondenceNoteDto> Notes { get; } = [];
    public ObservableCollection<CorrespondenceHistoryDto> History { get; } = [];
    public ObservableCollection<StagingBatchDto> AvailableStagingBatches { get; } = [];
    public ObservableCollection<DigitalSignatureItemDto> Signatures { get; } = [];
    public ObservableCollection<AvailableDelegationDto> AvailableDelegations { get; } = [];
    public ObservableCollection<AllowedNotifyPeerDto> AllowedNotifyPeers { get; } = [];
    public ObservableCollection<ExternalEntityDto> CcRecipients { get; } = [];
    public ObservableCollection<CorrespondenceRecipientDto> Recipients { get; } = [];

    private List<EmployeeDto> _allEmployees = [];

    public CorrespondenceCardViewModel(ITarasolApiClient api, ISessionContext session)
    {
        _api = api;
        _session = session;
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(IsBusy))
            {
                OnPropertyChanged(nameof(CanSave));
            }
        };
    }

    public bool IsEditable => IsCreateMode && _session.HasPermission("Correspondence.Create");

    public bool CanSave => IsEditable && !IsBusy && (IsCreateMode || IsDirty);
    public bool ShowPostSaveActions => !IsCreateMode && CorrespondenceId.HasValue;
    public bool ShowReplyToInboundButton => !IsCreateMode && CorrespondenceId.HasValue && Direction == CorrespondenceDirection.Inbound;

    public bool CanCreateExternalEntity => _session.HasPermission("Directory.Create");
    public bool CanSignCorrespondence => _session.HasPermission("Correspondence.Sign");

    public bool IsExternalEntityVisible => Direction != CorrespondenceDirection.Internal;
    public bool IsOutboundCreateMode => IsCreateMode && Direction == CorrespondenceDirection.Outbound;
    public string CardHeading => IsCreateMode
        ? Direction switch
        {
            CorrespondenceDirection.Outbound => "قيد صادر إداري جديد",
            CorrespondenceDirection.Internal => "إنشاء مذكرة داخلية جديدة",
            _ => "قيد وارد إداري جديد"
        }
        : $"بطاقة المعاملة: {RegistryNumberDisplay}";

    public string EstimatedRouteDuePreview =>
        $"تاريخ الاستحقاق التقديري (السبت-الأربعاء): {ClientPolicyHelper.EstimateDueWorkdays(_session.CurrentServerLocalTime.DateTime, RouteStepWorkdays):yyyy/MM/dd}";

    public bool CanOpenRoutingModal => !IsCreateMode && CorrespondenceId.HasValue && CanActAsHolder && _session.HasPermission("Routing.Create");

    partial void OnIsCreateModeChanged(bool value) => OnPropertyChanged(nameof(CanOpenRoutingModal));
    partial void OnCorrespondenceIdChanged(Guid? value) => OnPropertyChanged(nameof(CanOpenRoutingModal));
    partial void OnIsRoutingLockedChanged(bool value) => OnPropertyChanged(nameof(CanOpenRoutingModal));
    partial void OnCanActAsHolderChanged(bool value) => OnPropertyChanged(nameof(CanOpenRoutingModal));

    public event EventHandler? BackRequested;
    public event EventHandler<Guid>? OpenBarcodeRequested;
    public event EventHandler<Guid>? OpenTimelineRequested;
    public event EventHandler<(Guid CorrespondenceId, Guid AttachmentId)>? OpenAttachmentInViewerRequested;
    public event EventHandler<(Guid SignatureId, string Title, Guid? CorrespondenceId)>? OpenSignedPdfInViewerRequested;
    public event EventHandler<Guid?>? OpenScannerRequested;
    public event EventHandler<OpenRoutingModalArgs>? OpenRoutingModalRequested;
    public event EventHandler<(CorrespondenceDirection Direction, Guid RelatedId, string SubjectHint)>? CreateLinkedReplyRequested;

    partial void OnDirectionChanged(CorrespondenceDirection value)
    {
        OnPropertyChanged(nameof(IsExternalEntityVisible));
        OnPropertyChanged(nameof(IsOutboundCreateMode));
        OnPropertyChanged(nameof(CardHeading));
        OnPropertyChanged(nameof(ShowReplyToInboundButton));
        MarkDirtyIfUserEdit();
    }

    partial void OnSubjectChanged(string value) => MarkDirtyIfUserEdit();
    partial void OnSummaryArChanged(string? value) => MarkDirtyIfUserEdit();
    partial void OnSearchTagsChanged(string? value) => MarkDirtyIfUserEdit();
    partial void OnClassificationArChanged(string value) => MarkDirtyIfUserEdit();
    partial void OnPriorityChanged(PriorityLevel value) => MarkDirtyIfUserEdit();
    partial void OnSecrecyLevelChanged(SecrecyLevel value) => MarkDirtyIfUserEdit();
    partial void OnSelectedExternalEntityIdChanged(Guid? value) => MarkDirtyIfUserEdit();
    partial void OnExternalReferenceNumberChanged(string? value) => MarkDirtyIfUserEdit();
    partial void OnExternalDocumentDateChanged(DateTime? value) => MarkDirtyIfUserEdit();
    partial void OnNeedsReplyChanged(bool value) => MarkDirtyIfUserEdit();
    partial void OnCustomDueWorkdaysChanged(int? value) => MarkDirtyIfUserEdit();
    partial void OnIsDirtyChanged(bool value) => OnPropertyChanged(nameof(CanSave));

    private void MarkDirtyIfUserEdit()
    {
        if (!_suppressDirtyTracking)
        {
            IsDirty = true;
        }
    }

    partial void OnRouteStepWorkdaysChanged(int value)
    {
        OnPropertyChanged(nameof(EstimatedRouteDuePreview));
    }

    partial void OnOwnerDepartmentIdChanged(Guid? value)
    {
        FilterDepartmentChildren(value, OwnerSections, OwnerEmployees);
        OwnerSectionId = OwnerSections.FirstOrDefault()?.Id;
        AssignedEmployeeId = OwnerEmployees.FirstOrDefault()?.Id;
    }

    partial void OnRouteDepartmentIdChanged(Guid? value)
    {
        FilterDepartmentChildren(value, RouteSections, RouteEmployees);
        RouteSectionId = RouteSections.FirstOrDefault()?.Id;
        RouteEmployeeId = null;
    }

    public async Task InitializeCreateAsync(CorrespondenceDirection direction, Guid? relatedId = null, string? subjectHint = null)
    {
        await EnsureDirectoryLoadedAsync();
        _suppressDirtyTracking = true;
        try
        {
            ClearMessages();
            IsCreateMode = true;
            CorrespondenceId = null;
            SelectedTabIndex = 0;
            Direction = direction;
            Status = CorrespondenceStatus.Registered;
            Priority = PriorityLevel.Normal;
            SecrecyLevel = SecrecyLevel.Public;
            ClassificationAr = ClassificationOptions.FirstOrDefault() ?? "معاملة إدارية";
            SourceTypeAr = SourceTypeOptions.FirstOrDefault() ?? "جهة خارجية";
            RegistryNumberDisplay = "يُعتمد ذرياً عند الحفظ";
            ServerDateDisplay = $"{_session.ServerHijriDate} هـ  |  {_session.CurrentServerLocalTime:yyyy/MM/dd HH:mm}";
            Subject = subjectHint ?? string.Empty;
            SummaryAr = null;
            SearchTags = null;
            SelectedExternalEntityId = null;
            ExternalReferenceNumber = null;
            ExternalDocumentDate = null;
            CustomDueWorkdays = null;
            RelatedCorrespondenceId = relatedId;
            IsRoutingLocked = false;
            LockReason = null;
            IsDelivered = false;
            IsSettled = false;
            SettlementNote = null;
            SignedQrPayload = null;
            QrPreviewImage = null;
            HasActiveSignatures = false;
            SignatureLockBanner = string.Empty;
            SelectedNotifyPeer = null;

            OwnerDepartmentId = _session.CurrentUser?.DepartmentId ?? Departments.FirstOrDefault()?.Id;
            RouteDepartmentId = Departments.FirstOrDefault()?.Id;

            Attachments.Clear();
            Routings.Clear();
            Notes.Clear();
            History.Clear();
            Signatures.Clear();
            AvailableDelegations.Clear();
            AllowedNotifyPeers.Clear();
            CcRecipients.Clear();
            Recipients.Clear();
            ScopedNotificationText = string.Empty;
            IsDirty = false;
        }
        finally
        {
            _suppressDirtyTracking = false;
        }
        NotifyEditableState();
    }

    public async Task LoadExistingAsync(Guid id)
    {
        await EnsureDirectoryLoadedAsync();
        await RunSafeAsync(async () =>
        {
            var detail = await _api.GetCorrespondenceDetailAsync(id);
            ApplyDetail(detail);
            await RefreshQrAndStagingAsync(id);
        });
    }

    private async Task EnsureDirectoryLoadedAsync()
    {
        if (Departments.Count > 0) return;

        var depsTask = _api.GetDepartmentsAsync();
        var empTask = _api.GetEmployeesAsync();
        var entTask = _api.GetExternalEntitiesAsync();
        var lookupsTask = _api.GetLookupsAsync();
        await Task.WhenAll(depsTask, empTask, entTask, lookupsTask);

        Departments.Clear();
        foreach (var d in depsTask.Result) Departments.Add(d);

        _allEmployees = empTask.Result.ToList();

        ExternalEntities.Clear();
        foreach (var e in entTask.Result.Where(x => x.IsActive)) ExternalEntities.Add(e);

        var classLookups = lookupsTask.Result
            .Where(l => string.Equals(l.Category, "Classification", StringComparison.OrdinalIgnoreCase)
                     || string.Equals(l.Category, "DocumentType", StringComparison.OrdinalIgnoreCase))
            .Select(l => l.NameAr)
            .Distinct()
            .ToList();
        if (classLookups.Count > 0)
        {
            ClassificationOptions.Clear();
            foreach (var c in classLookups) ClassificationOptions.Add(c);
            if (!ClassificationOptions.Contains(ClassificationAr))
            {
                ClassificationAr = ClassificationOptions[0];
            }
        }

        var sourceLookups = lookupsTask.Result
            .Where(l => string.Equals(l.Category, "SourceType", StringComparison.OrdinalIgnoreCase))
            .Select(l => l.NameAr)
            .Distinct()
            .ToList();
        if (sourceLookups.Count > 0)
        {
            SourceTypeOptions.Clear();
            foreach (var s in sourceLookups) SourceTypeOptions.Add(s);
            if (!SourceTypeOptions.Contains(SourceTypeAr))
            {
                SourceTypeAr = SourceTypeOptions[0];
            }
        }

        var lockLookups = lookupsTask.Result
            .Where(l => string.Equals(l.Category, "LockReason", StringComparison.OrdinalIgnoreCase))
            .Select(l => l.NameAr)
            .Distinct()
            .ToList();
        if (lockLookups.Count > 0)
        {
            LockReasonOptions.Clear();
            foreach (var r in lockLookups) LockReasonOptions.Add(r);
        }
    }

    private void ApplyDetail(CorrespondenceDetailDto d)
    {
        _suppressDirtyTracking = true;
        try
        {
            IsCreateMode = false;
            CorrespondenceId = d.Id;
            Direction = d.Direction;
            Status = d.Status;
            Priority = d.Priority;
            SecrecyLevel = d.SecrecyLevel;
            ClassificationAr = d.ClassificationAr;
            SourceTypeAr = d.SourceTypeAr;
            Subject = d.Subject;
            SummaryAr = d.SummaryAr;
            SearchTags = d.SearchTags;
            SelectedExternalEntityId = d.ExternalEntityId;
            ExternalReferenceNumber = d.ExternalReferenceNumber;
            ExternalDocumentDate = d.ExternalDocumentDate?.ToDateTime(TimeOnly.MinValue);
            OwnerDepartmentId = d.OwnerDepartmentId;
            OwnerSectionId = d.OwnerSectionId;
            AssignedEmployeeId = d.AssignedEmployeeId;
            NeedsReply = d.NeedsReply;
            RegistryNumberDisplay = d.RegistryNumber;
            ServerDateDisplay = $"{d.RegisteredHijriDate} هـ  |  {d.RegisteredAtUtc.AddHours(3):yyyy/MM/dd HH:mm}";
            DueDateHijri = d.DueDateHijri;
            IsRoutingLocked = d.IsRoutingLocked;
            LockReason = d.LockReason;
            IsDelivered = d.IsDelivered;
            IsSettled = d.IsSettled;
            SettlementNote = d.SettlementNote;
            CanActAsHolder = d.CanActAsHolder;
            CanReturn = d.CanReturn;
            CanAssignInternally = d.CanAssignInternally;
            ActiveCallerRoutingId = d.ActiveCallerRoutingId;
            CurrentHolderSummaryAr = d.Status is CorrespondenceStatus.Archived or CorrespondenceStatus.Closed
                ? "المعاملة مؤرشفة ومنتهية."
                : d.WaitingMode == RoutingMode.SharedNeedsReply
                    ? $"بانتظار ردود ({d.WaitingPendingCount}) جهة/جهات — لا يملك المُحيل أي إجراء حالياً."
                    : d.WaitingMode == RoutingMode.SharedForInfo
                        ? $"مشتركة للاطلاع — بانتظار أرشفة ({d.WaitingPendingCount}) نسخة/نسخ."
                        : d.WaitingMode == RoutingMode.InternalAssignment
                            ? "بانتظار رد الموظف المكلَّف داخل الجهة."
                            : !string.IsNullOrWhiteSpace(d.CurrentHolderEmployeeNameAr)
                                ? $"في مسؤولية: {d.CurrentHolderEmployeeNameAr} ({d.CurrentHolderDepartmentNameAr})"
                                : $"في مسؤولية: {d.CurrentHolderDepartmentNameAr ?? "غير محددة"}";
            RelatedCorrespondenceId = d.RelatedCorrespondenceId;
            SignedQrPayload = d.SignedQrPayload;

            Attachments.Clear();
            foreach (var a in d.Attachments) Attachments.Add(a);
            Routings.Clear();
            foreach (var r in d.Routings) Routings.Add(r);
            Notes.Clear();
            foreach (var n in d.Notes) Notes.Add(n);
            History.Clear();
            foreach (var h in d.History) History.Add(h);
            Recipients.Clear();
            if (d.Recipients is not null)
            {
                foreach (var rec in d.Recipients) Recipients.Add(rec);
            }
            IsDirty = false;
        }
        finally
        {
            _suppressDirtyTracking = false;
        }

        NotifyEditableState();
    }

    private void NotifyEditableState()
    {
        OnPropertyChanged(nameof(IsEditable));
        OnPropertyChanged(nameof(CanSave));
        OnPropertyChanged(nameof(ShowPostSaveActions));
        OnPropertyChanged(nameof(ShowReplyToInboundButton));
        OnPropertyChanged(nameof(CanOpenRoutingModal));
        OnPropertyChanged(nameof(IsOutboundCreateMode));
        OnPropertyChanged(nameof(CardHeading));
    }

    private void FilterDepartmentChildren(Guid? departmentId, ObservableCollection<SectionDto> targetSections, ObservableCollection<EmployeeDto> targetEmployees)
    {
        targetSections.Clear();
        targetEmployees.Clear();
        if (!departmentId.HasValue) return;

        var dept = Departments.FirstOrDefault(d => d.Id == departmentId.Value);
        if (dept is not null)
        {
            foreach (var s in dept.Sections) targetSections.Add(s);
        }

        foreach (var emp in _allEmployees.Where(e => e.DepartmentId == departmentId.Value))
        {
            targetEmployees.Add(emp);
        }
    }

    [RelayCommand]
    private void ToggleAdditionalOptions() => ShowAdditionalOptions = !ShowAdditionalOptions;

    [RelayCommand]
    private void ToggleQuickAddEntity() => IsQuickAddEntityOpen = !IsQuickAddEntityOpen;

    [RelayCommand]
    private async Task SaveQuickExternalEntityAsync()
    {
        if (string.IsNullOrWhiteSpace(NewEntityCode) || string.IsNullOrWhiteSpace(NewEntityName))
        {
            ErrorMessage = "يرجى إدخال رمز الجهة واسمها.";
            return;
        }

        await RunSafeAsync(async () =>
        {
            var created = await _api.CreateExternalEntityAsync(new CreateExternalEntityRequestDto(
                NewEntityCode.Trim(), NewEntityName.Trim(), NewEntityType.Trim(), null, null, null, null));
            ExternalEntities.Add(created);
            SelectedExternalEntityId = created.Id;
            NewEntityCode = string.Empty;
            NewEntityName = string.Empty;
            IsQuickAddEntityOpen = false;
        }, "تمت إضافة الجهة الخارجية واختيارها في البطاقة.");
    }

    [RelayCommand]
    public async Task SaveAsync()
    {
        if (string.IsNullOrWhiteSpace(Subject))
        {
            ErrorMessage = "يرجى إدخال موضوع المعاملة.";
            return;
        }
        if (OwnerDepartmentId is null)
        {
            ErrorMessage = "يرجى تحديد الإدارة المالكة للمعاملة.";
            return;
        }

        await RunSafeAsync(async () =>
        {
            DateOnly? extDate = ExternalDocumentDate.HasValue
                ? DateOnly.FromDateTime(ExternalDocumentDate.Value)
                : null;

            if (IsCreateMode || !CorrespondenceId.HasValue)
            {
                List<CorrespondenceRecipientInputDto>? recList = null;
                if (Direction == CorrespondenceDirection.Outbound)
                {
                    recList = [];
                    if (SelectedExternalEntityId.HasValue)
                    {
                        recList.Add(new CorrespondenceRecipientInputDto(SelectedExternalEntityId.Value, RecipientRole.PrimaryOriginal));
                    }
                    foreach (var cc in CcRecipients)
                    {
                        if (cc.Id != SelectedExternalEntityId && recList.All(x => x.ExternalEntityId != cc.Id))
                        {
                            recList.Add(new CorrespondenceRecipientInputDto(cc.Id, RecipientRole.CcCopy));
                        }
                    }
                    if (recList.Count == 0) recList = null;
                }

                var req = new CreateCorrespondenceRequestDto(
                    Direction,
                    ClassificationAr,
                    SourceTypeAr,
                    Subject.Trim(),
                    SummaryAr,
                    SearchTags,
                    Direction == CorrespondenceDirection.Internal ? null : SelectedExternalEntityId,
                    ExternalReferenceNumber,
                    extDate,
                    Priority,
                    SecrecyLevel,
                    OwnerDepartmentId.Value,
                    OwnerSectionId,
                    AssignedEmployeeId,
                    CustomDueWorkdays,
                    NeedsReply,
                    null,
                    recList,
                    RelatedCorrespondenceId);

                var created = await _api.CreateCorrespondenceAsync(req);
                ApplyDetail(created);
                await RefreshQrAndStagingAsync(created.Id);
                SuccessMessage = $"تم قيد المعاملة بنجاح بالرقم الذري: {created.RegistryNumber}";
            }
            else
            {
                var upd = new UpdateCorrespondenceRequestDto(
                    Subject.Trim(),
                    SummaryAr,
                    SearchTags,
                    ClassificationAr,
                    Priority,
                    SecrecyLevel,
                    Direction == CorrespondenceDirection.Internal ? null : SelectedExternalEntityId,
                    ExternalReferenceNumber,
                    extDate,
                    NeedsReply);

                await _api.UpdateCorrespondenceAsync(CorrespondenceId.Value, upd);
                var fresh = await _api.GetCorrespondenceDetailAsync(CorrespondenceId.Value);
                ApplyDetail(fresh);
                SuccessMessage = "تم حفظ تعديلات المعاملة بنجاح.";
            }
        });
    }

    [RelayCommand]
    private void UploadAttachment()
    {
        if (!CorrespondenceId.HasValue)
        {
            ErrorMessage = "احفظ المعاملة أولاً لتوليد الرقم الذري قبل رفع المرفقات.";
            return;
        }
        if (!CanActAsHolder)
        {
            ErrorMessage = "إضافة مرفق جديد متاحة فقط لمن هي المعاملة في مسؤوليته الحالية.";
            return;
        }

        var dlg = new OpenFileDialog
        {
            Filter = "ملفات PDF والصور|*.pdf;*.png;*.jpg;*.jpeg;*.tif;*.tiff",
            Title = "اختيار ملف للمعاينة قبل الإرفاق"
        };
        if (dlg.ShowDialog() != true) return;

        PendingUploadFilePath = dlg.FileName;
        PendingUploadFileName = Path.GetFileName(dlg.FileName);
        var info = new FileInfo(dlg.FileName);
        PendingUploadSizeDisplay = info.Length >= 1024 * 1024
            ? $"{info.Length / 1024d / 1024d:0.00} ميجابايت"
            : $"{Math.Max(1, info.Length / 1024d):0} كيلوبايت";

        PendingUploadPreviewImage = null;
        _pendingUploadPdfBytes = null;
        IsPendingUploadPdf = false;
        PendingUploadCurrentPage = 1;
        PendingUploadTotalPages = 1;
        var ext = Path.GetExtension(dlg.FileName).ToLowerInvariant();
        if (ext == ".pdf")
        {
            try
            {
                var pdfBytes = File.ReadAllBytes(dlg.FileName);
                _pendingUploadPdfBytes = pdfBytes;
                IsPendingUploadPdf = true;
                PendingUploadTotalPages = Math.Max(1, DocumentRenderHelper.GetPdfPageCount(pdfBytes));
                PendingUploadCurrentPage = 1;
                PendingUploadPreviewImage = DocumentRenderHelper.RenderDocumentPage(pdfBytes, "application/pdf", 0, dpi: 120);
                OnPropertyChanged(nameof(PendingUploadPageCounterDisplay));
            }
            catch
            {
                PendingUploadPreviewImage = null;
                _pendingUploadPdfBytes = null;
                IsPendingUploadPdf = false;
            }
        }
        else if (ext is ".png" or ".jpg" or ".jpeg" or ".tif" or ".tiff")
        {
            try
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.UriSource = new Uri(dlg.FileName);
                bmp.DecodePixelWidth = 600;
                bmp.EndInit();
                bmp.Freeze();
                PendingUploadPreviewImage = bmp;
            }
            catch
            {
                PendingUploadPreviewImage = null;
            }
        }

        IsUploadPreviewModalOpen = true;
    }

    [RelayCommand]
    private void PendingUploadPrevPage()
    {
        if (!IsPendingUploadPdf || _pendingUploadPdfBytes is null || PendingUploadCurrentPage <= 1) return;
        PendingUploadCurrentPage--;
        PendingUploadPreviewImage = DocumentRenderHelper.RenderDocumentPage(_pendingUploadPdfBytes, "application/pdf", PendingUploadCurrentPage - 1, dpi: 120);
        OnPropertyChanged(nameof(PendingUploadPageCounterDisplay));
    }

    [RelayCommand]
    private void PendingUploadNextPage()
    {
        if (!IsPendingUploadPdf || _pendingUploadPdfBytes is null || PendingUploadCurrentPage >= PendingUploadTotalPages) return;
        PendingUploadCurrentPage++;
        PendingUploadPreviewImage = DocumentRenderHelper.RenderDocumentPage(_pendingUploadPdfBytes, "application/pdf", PendingUploadCurrentPage - 1, dpi: 120);
        OnPropertyChanged(nameof(PendingUploadPageCounterDisplay));
    }

    [RelayCommand]
    private void CancelUploadAttachment()
    {
        IsUploadPreviewModalOpen = false;
        PendingUploadFilePath = null;
        PendingUploadFileName = string.Empty;
        PendingUploadSizeDisplay = string.Empty;
        PendingUploadPreviewImage = null;
        _pendingUploadPdfBytes = null;
        IsPendingUploadPdf = false;
        PendingUploadCurrentPage = 1;
        PendingUploadTotalPages = 1;
    }

    [RelayCommand]
    private async Task ConfirmUploadAttachmentAsync()
    {
        if (!CorrespondenceId.HasValue || string.IsNullOrWhiteSpace(PendingUploadFilePath)) return;
        var filePath = PendingUploadFilePath;
        var pages = IsPendingUploadPdf ? Math.Max(1, PendingUploadTotalPages) : 1;
        await RunSafeAsync(async () =>
        {
            await _api.UploadAttachmentAsync(CorrespondenceId.Value, filePath, AttachmentScanMode.DigitalUpload, pages, Attachments.Count == 0);
            CancelUploadAttachment();
            var fresh = await _api.GetCorrespondenceDetailAsync(CorrespondenceId.Value);
            ApplyDetail(fresh);
        }, "تم تشفير الملف وحفظه مع بصمته الرقمية بنجاح.");
    }

    [RelayCommand]
    private void OpenTimeline()
    {
        if (CorrespondenceId.HasValue && CorrespondenceId.Value != Guid.Empty)
        {
            OpenTimelineRequested?.Invoke(this, CorrespondenceId.Value);
        }
    }

    [RelayCommand]
    private async Task ArchiveElectronicAsync()
    {
        if (!CorrespondenceId.HasValue) return;
        await RunSafeAsync(async () =>
        {
            await _api.ArchiveElectronicAsync(CorrespondenceId.Value);
            var fresh = await _api.GetCorrespondenceDetailAsync(CorrespondenceId.Value);
            ApplyDetail(fresh);
            await _api.GetQueueCountsAsync();
        }, "تمت أرشفة المعاملة وإنهاؤها بنجاح.");
    }

    [RelayCommand]
    private void ViewAttachment(CorrespondenceAttachmentDto? item)
    {
        if (item is null || !CorrespondenceId.HasValue) return;
        OpenAttachmentInViewerRequested?.Invoke(this, (CorrespondenceId.Value, item.Id));
    }

    [RelayCommand]
    private async Task DeleteAttachmentAsync(CorrespondenceAttachmentDto? item)
    {
        if (item is null || !CorrespondenceId.HasValue) return;
        await RunSafeAsync(async () =>
        {
            await _api.DeleteAttachmentAsync(item.Id);
            var fresh = await _api.GetCorrespondenceDetailAsync(CorrespondenceId.Value);
            ApplyDetail(fresh);
        }, "تم حذف المرفق منطقياً.");
    }

    [RelayCommand]
    private async Task ImportStagingBatchAsync()
    {
        if (!CorrespondenceId.HasValue || SelectedStagingBatch is null)
        {
            ErrorMessage = "يرجى حفظ المعاملة واختيار حزمة تجهيز.";
            return;
        }

        await RunSafeAsync(async () =>
        {
            await _api.CommitStagingBatchAsync(SelectedStagingBatch.Id, CorrespondenceId.Value, Attachments.Count == 0);
            var fresh = await _api.GetCorrespondenceDetailAsync(CorrespondenceId.Value);
            ApplyDetail(fresh);
            await RefreshQrAndStagingAsync(CorrespondenceId.Value);
        }, "تم ضم حزمة المسح الضوئي إلى المرفقات.");
    }

    [RelayCommand]
    private void OpenRoutingModal()
    {
        if (!CorrespondenceId.HasValue || IsCreateMode)
        {
            ErrorMessage = "احفظ المعاملة أولاً قبل إحالتها.";
            return;
        }
        if (IsRoutingLocked)
        {
            ErrorMessage = $"المعاملة مقفولة عن الإحالة: {LockReason}";
            return;
        }
        OpenRoutingModalRequested?.Invoke(this, new OpenRoutingModalArgs(
            CorrespondenceId.Value,
            RegistryNumberDisplay,
            Subject,
            IsRoutingLocked,
            LockReason));
    }

    [RelayCommand]
    private async Task ReceiveRoutingAsync(CorrespondenceRoutingDto? routing)
    {
        if (routing is null || !CorrespondenceId.HasValue) return;
        await RunSafeAsync(async () =>
        {
            await _api.ReceiveRoutingAsync(routing.Id);
            var fresh = await _api.GetCorrespondenceDetailAsync(CorrespondenceId.Value);
            ApplyDetail(fresh);
            await _api.GetQueueCountsAsync();
        }, "تم تأكيد استلام الإحالة.");
    }

    [RelayCommand]
    private async Task ToggleRoutingLockAsync()
    {
        if (!CorrespondenceId.HasValue) return;
        if (string.IsNullOrWhiteSpace(LockActionReasonInput))
        {
            ErrorMessage = "السبب الإلزامي مطلوب لتغيير قفل إتاحة التراسل (BR-02).";
            return;
        }

        await RunSafeAsync(async () =>
        {
            if (IsRoutingLocked)
            {
                await _api.UnlockCorrespondenceAsync(CorrespondenceId.Value, LockActionReasonInput.Trim());
            }
            else
            {
                await _api.LockCorrespondenceAsync(CorrespondenceId.Value, LockActionReasonInput.Trim());
            }
            LockActionReasonInput = string.Empty;
            var fresh = await _api.GetCorrespondenceDetailAsync(CorrespondenceId.Value);
            ApplyDetail(fresh);
        }, "تم تحديث حالة قفل إتاحة التراسل وتوثيق السبب.");
    }

    [RelayCommand]
    private async Task ExtendDueDateAsync()
    {
        if (!CorrespondenceId.HasValue) return;
        if (string.IsNullOrWhiteSpace(ExtendReasonInput))
        {
            ErrorMessage = "سبب تمديد مهلة الرد إلزامي وموثّق في الأثر التدقيقي (BR-10).";
            return;
        }

        await RunSafeAsync(async () =>
        {
            await _api.ExtendDueDateAsync(CorrespondenceId.Value, ExtendWorkdays, ExtendReasonInput.Trim());
            ExtendReasonInput = string.Empty;
            var fresh = await _api.GetCorrespondenceDetailAsync(CorrespondenceId.Value);
            ApplyDetail(fresh);
        }, "تم تمديد المهلة بأيام العمل الرسمية وتوثيق السبب.");
    }

    [RelayCommand]
    private async Task AddNoteAsync()
    {
        if (!CorrespondenceId.HasValue || string.IsNullOrWhiteSpace(NewNoteText))
        {
            ErrorMessage = "أدخل نص الملاحظة أولاً.";
            return;
        }

        await RunSafeAsync(async () =>
        {
            await _api.AddNoteAsync(CorrespondenceId.Value, NewNoteText.Trim(), NewNoteConfidential, false);
            NewNoteText = string.Empty;
            var fresh = await _api.GetCorrespondenceDetailAsync(CorrespondenceId.Value);
            ApplyDetail(fresh);
        }, "تمت إضافة الملاحظة المؤرخة.");
    }

    [RelayCommand]
    private async Task MarkDeliveredAsync()
    {
        if (!CorrespondenceId.HasValue) return;
        await RunSafeAsync(async () =>
        {
            await _api.DeliverCorrespondenceAsync(CorrespondenceId.Value);
            var fresh = await _api.GetCorrespondenceDetailAsync(CorrespondenceId.Value);
            ApplyDetail(fresh);
        }, "تم توثيق تسليم الصادر.");
    }

    [RelayCommand]
    private async Task SettleCorrespondenceAsync()
    {
        if (!CorrespondenceId.HasValue) return;
        await RunSafeAsync(async () =>
        {
            await _api.SettleCorrespondenceAsync(CorrespondenceId.Value, RelatedCorrespondenceId, SettlementNote);
            var fresh = await _api.GetCorrespondenceDetailAsync(CorrespondenceId.Value);
            ApplyDetail(fresh);
        }, "تم تسديد المعاملة وإغلاق مسارها بنجاح.");
    }

    [RelayCommand]
    private void CreateLinkedReply()
    {
        if (!CorrespondenceId.HasValue) return;
        CreateLinkedReplyRequested?.Invoke(this, (CorrespondenceDirection.Outbound, CorrespondenceId.Value, $"رد على: {Subject}"));
    }

    [RelayCommand]
    private async Task ExportCoverSheetAsync()
    {
        if (!CorrespondenceId.HasValue) return;
        await RunSafeAsync(async () =>
        {
            var generated = await _api.GenerateReportAsync("RPT-22", ReportOutputFormat.Pdf, new ReportFilterRequestDto { CorrespondenceId = CorrespondenceId.Value });
            var dlg = new SaveFileDialog { FileName = generated.FileName, Filter = "PDF Document (*.pdf)|*.pdf" };
            if (dlg.ShowDialog() == true)
            {
                await File.WriteAllBytesAsync(dlg.FileName, generated.Content);
                SuccessMessage = $"تم إصدار سند القيد (A5): {dlg.FileName}";
            }
        });
    }

    [RelayCommand]
    private void OpenBarcodeView()
    {
        if (CorrespondenceId.HasValue)
        {
            OpenBarcodeRequested?.Invoke(this, CorrespondenceId.Value);
        }
    }

    [RelayCommand]
    private void OpenScanner() => OpenScannerRequested?.Invoke(this, CorrespondenceId);

    [RelayCommand]
    private void GoBack() => BackRequested?.Invoke(this, EventArgs.Empty);

    private async Task RefreshQrAndStagingAsync(Guid id)
    {
        try
        {
            var pngBytes = await _api.GetQrPngAsync(id);
            QrPreviewImage = pngBytes is { Length: > 0 } ? BytesToBitmapImage(pngBytes) : null;
        }
        catch
        {
            // Non-fatal QR preview
        }

        await RefreshSignaturesCoreAsync(id);
        await RefreshAllowedNotifyPeersCoreAsync(id);
    }

    private async Task RefreshAllowedNotifyPeersCoreAsync(Guid correspondenceId)
    {
        SelectedNotifyPeer = null;
        try
        {
            var peers = await _api.GetAllowedNotifyPeersAsync(correspondenceId);
            AllowedNotifyPeers.Clear();
            foreach (var p in peers) AllowedNotifyPeers.Add(p);
            SelectedNotifyPeer = AllowedNotifyPeers.FirstOrDefault();
        }
        catch
        {
            AllowedNotifyPeers.Clear();
        }
    }

    [RelayCommand]
    private void AddCcRecipient()
    {
        if (SelectedCcEntityToAdd is null) return;
        if (SelectedCcEntityToAdd.Id == SelectedExternalEntityId)
        {
            ErrorMessage = "هذه الجهة محددة بالفعل كمستلم أصلي.";
            return;
        }
        if (CcRecipients.All(x => x.Id != SelectedCcEntityToAdd.Id))
        {
            CcRecipients.Add(SelectedCcEntityToAdd);
        }
    }

    [RelayCommand]
    private void RemoveCcRecipient(ExternalEntityDto? entity)
    {
        if (entity is not null) CcRecipients.Remove(entity);
    }

    [RelayCommand]
    private async Task MarkRecipientDeliveredAsync(CorrespondenceRecipientDto? item)
    {
        if (item is null || !CorrespondenceId.HasValue) return;
        await RunSafeAsync(async () =>
        {
            await _api.MarkRecipientDeliveredAsync(CorrespondenceId.Value, item.Id, new MarkRecipientDeliveredRequestDto(null, null));
            var fresh = await _api.GetCorrespondenceDetailAsync(CorrespondenceId.Value);
            ApplyDetail(fresh);
        }, $"تم توثيق تسليم النسخة للجهة ({item.ExternalEntityNameAr}).");
    }

    [RelayCommand]
    private async Task SendScopedNotificationAsync()
    {
        if (!CorrespondenceId.HasValue || SelectedNotifyPeer is null)
        {
            ErrorMessage = "يرجى اختيار أحد أطراف الإحالة المصرح لهم من القائمة المقيّدة.";
            return;
        }
        if (string.IsNullOrWhiteSpace(ScopedNotificationText))
        {
            ErrorMessage = "يرجى كتابة نص الإشعار قبل الإرسال.";
            return;
        }

        await RunSafeAsync(async () =>
        {
            var res = await _api.SendScopedPeerNotificationAsync(
                CorrespondenceId.Value,
                new SendScopedPeerNotificationRequestDto(SelectedNotifyPeer.UserId, ScopedNotificationText.Trim()));
            ScopedNotificationText = string.Empty;
            var fresh = await _api.GetCorrespondenceDetailAsync(CorrespondenceId.Value);
            ApplyDetail(fresh);
            await RefreshAllowedNotifyPeersCoreAsync(CorrespondenceId.Value);
            SuccessMessage = res.MessageAr;
        });
    }

    private async Task RefreshSignaturesCoreAsync(Guid correspondenceId)
    {
        try
        {
            var sigTask = _api.GetCorrespondenceSignaturesAsync(correspondenceId);
            var meTask = _api.GetMySignatureProfileAsync();
            await Task.WhenAll(sigTask, meTask);

            Signatures.Clear();
            foreach (var s in sigTask.Result)
            {
                Signatures.Add(s);
            }

            var validCount = Signatures.Count(s => s.Status == DigitalSignatureStatus.Valid);
            HasActiveSignatures = validCount > 0;
            SignatureLockBanner = HasActiveSignatures
                ? $"تحتوي المعاملة على {validCount} توقيع/توقيعات إلكترونية سارية — التعديل أو حذف المرفقات الموقّعة مقفل وفق سياسة BR-SIGN-LOCK."
                : string.Empty;

            AvailableDelegations.Clear();
            foreach (var d in meTask.Result.ActiveDelegations)
            {
                AvailableDelegations.Add(d);
            }

            NotifyEditableState();
        }
        catch
        {
            // Non-fatal if user profile has no signature capability
        }
    }

    [RelayCommand]
    private void OpenSignAttachment(CorrespondenceAttachmentDto? item)
    {
        if (item is null) return;
        ErrorMessage = null;
        AttachmentToSign = item;
        AttachSigningPin = string.Empty;
        AttachSelectedDelegation = null;
        IsAttachSignModalOpen = true;
    }

    [RelayCommand]
    private void ClearAttachDelegation() => AttachSelectedDelegation = null;

    [RelayCommand]
    private void CancelSignAttachment()
    {
        IsAttachSignModalOpen = false;
        AttachmentToSign = null;
        AttachSigningPin = string.Empty;
    }

    [RelayCommand]
    private async Task ConfirmSignAttachmentAsync()
    {
        if (AttachmentToSign is null || !CorrespondenceId.HasValue) return;
        if (string.IsNullOrWhiteSpace(AttachSigningPin))
        {
            ErrorMessage = "يرجى إدخال رمز التوقيع الشخصي (PIN).";
            return;
        }

        await RunSafeAsync(async () =>
        {
            var res = await _api.SignAttachmentAsync(
                AttachmentToSign.Id,
                new SignAttachmentRequestDto(AttachSigningPin.Trim(), AttachSelectedDelegation?.DelegatorUserId, AttachIncludeStamp));

            IsAttachSignModalOpen = false;
            AttachSigningPin = string.Empty;
            var fresh = await _api.GetCorrespondenceDetailAsync(CorrespondenceId.Value);
            ApplyDetail(fresh);
            await RefreshSignaturesCoreAsync(CorrespondenceId.Value);
            SuccessMessage = $"{res.MessageAr} | الرقم التسلسلي: {res.CertificateSerial}";
        });
    }

    [RelayCommand]
    private void ViewSignedSignaturePdf(DigitalSignatureItemDto? item)
    {
        if (item is null) return;
        var title = $"مستند موقّع ({RegistryNumberDisplay}) — {item.SignerNameAr}";
        OpenSignedPdfInViewerRequested?.Invoke(this, (item.Id, title, CorrespondenceId));
    }

    [RelayCommand]
    private void OpenReissueRevoke()
    {
        ErrorMessage = null;
        ReissueReasonInput = string.Empty;
        IsReissueModalOpen = true;
    }

    [RelayCommand]
    private void CancelReissueRevoke()
    {
        IsReissueModalOpen = false;
        ReissueReasonInput = string.Empty;
    }

    [RelayCommand]
    private async Task ConfirmReissueRevokeAsync()
    {
        if (!CorrespondenceId.HasValue) return;
        if (string.IsNullOrWhiteSpace(ReissueReasonInput))
        {
            ErrorMessage = "يلزم كتابة سبب إبطال التوقيع لإصدار نسخة مصححة.";
            return;
        }

        await RunSafeAsync(async () =>
        {
            await _api.ReissueRevokeSignaturesAsync(CorrespondenceId.Value, ReissueReasonInput.Trim());
            IsReissueModalOpen = false;
            ReissueReasonInput = string.Empty;
            var fresh = await _api.GetCorrespondenceDetailAsync(CorrespondenceId.Value);
            ApplyDetail(fresh);
            await RefreshSignaturesCoreAsync(CorrespondenceId.Value);
            SuccessMessage = "تم إبطال التوقيعات السابقة وتوثيق المبرر في سجل التدقيق؛ يمكن الآن رفع أو إصدار النسخة المصححة.";
        });
    }

    private static BitmapImage BytesToBitmapImage(byte[] bytes)
    {
        using var ms = new MemoryStream(bytes);
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = ms;
        image.EndInit();
        image.Freeze();
        return image;
    }
}
