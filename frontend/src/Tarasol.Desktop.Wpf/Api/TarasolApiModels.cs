using System.Text.Json.Serialization;

namespace Tarasol.Desktop.Wpf.Api;

// Client-side mirrors of contracts/openapi.json schemas. Zero assembly dependency on backend.

public enum CorrespondenceDirection
{
    Inbound = 1,
    Outbound = 2,
    Internal = 3
}

public enum CorrespondenceStatus
{
    Registered = 1,
    UnderStudy = 2,
    Routed = 3,
    Replied = 4,
    Delivered = 5,
    Settled = 6,
    Archived = 7,
    Closed = 8
}

public enum PriorityLevel
{
    Normal = 1,
    Important = 2,
    Urgent = 3,
    VeryUrgent = 4
}

public enum SecrecyLevel
{
    Public = 1,
    Restricted = 2,
    Secret = 3,
    TopSecret = 4
}

public enum RlsScopeLevel
{
    SectionOnly = 1,
    Department = 2,
    DepartmentAndChildren = 3,
    AuthorityWide = 4
}

public enum RoutingActionType
{
    Forward = 1,
    ReferForOpinion = 2,
    ReturnForRevision = 3,
    CcCopy = 4,
    Reassign = 5
}

public enum RoutingMode
{
    ExclusiveTransfer = 1,
    SharedNeedsReply = 2,
    SharedForInfo = 3,
    ReturnToSender = 4,
    InternalAssignment = 5
}

public enum RoutingStatus
{
    PendingReceipt = 1,
    Received = 2,
    InProgress = 3,
    Completed = 4,
    Returned = 5,
    Escalated = 6,
    ArchivedCopy = 7
}

public enum AttachmentScanMode
{
    SinglePage = 1,
    MultiPage = 2,
    BatchStaging = 3,
    DigitalUpload = 4
}

public enum ReportOutputFormat
{
    Pdf = 1,
    Excel = 2,
    Zpl = 3,
    Word = 4
}

public enum SignatureCertificateStatus
{
    PendingSetup = 0,
    Active = 1,
    Locked = 2,
    Suspended = 3,
    Revoked = 4
}

public enum DigitalSignatureStatus
{
    Valid = 1,
    RevokedByReissue = 2
}

public enum RecipientRole
{
    PrimaryOriginal = 1,
    CcCopy = 2
}

public sealed record AuthLoginRequest(
    string Username,
    string Password,
    string ClientApp = "WpfDesktop",
    string? DeviceName = null);

public sealed record AuthRefreshRequest(string RefreshToken);

public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);

public sealed record CurrentUserProfileDto(
    Guid UserId,
    Guid EmployeeId,
    string Username,
    string FullNameAr,
    string JobTitleAr,
    Guid DepartmentId,
    string DepartmentNameAr,
    Guid? SectionId,
    string? SectionNameAr,
    string RoleCode,
    string RoleNameAr,
    bool IsAdminApp,
    int RlsScopeLevel,
    int ClearanceLevel,
    bool MustChangePassword,
    IReadOnlyList<short> AllowedHijriYears,
    IReadOnlyList<string> EffectivePermissions,
    DateTimeOffset ServerUtcNow,
    string ServerHijriDate,
    string ForensicTraceCode = "");

public sealed record AuthLoginResponse(
    string AccessToken,
    string RefreshToken,
    DateTimeOffset AccessTokenExpiresAtUtc,
    DateTimeOffset RefreshTokenExpiresAtUtc,
    CurrentUserProfileDto User);

public sealed record ProblemDetailsDto(
    string? Type,
    string? Title,
    int? Status,
    string? Detail,
    string? Instance)
{
    [JsonExtensionData]
    public Dictionary<string, object>? Extensions { get; init; }
}

public sealed record PagedResultDto<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages,
    bool HasPreviousPage,
    bool HasNextPage);

public sealed record CorrespondenceListItemDto(
    Guid Id,
    string RegistryNumber,
    short HijriYear,
    CorrespondenceDirection Direction,
    string ClassificationAr,
    string SourceTypeAr,
    string Subject,
    CorrespondenceStatus Status,
    PriorityLevel Priority,
    SecrecyLevel SecrecyLevel,
    DateTime RegisteredAtUtc,
    string RegisteredHijriDate,
    DateTime? DueDateUtc,
    string? DueDateHijri,
    bool IsRoutingLocked,
    string? LockReason,
    bool NeedsReply,
    string ReplyStatusAr,
    bool IsDelivered,
    bool IsSettled,
    Guid OwnerDepartmentId,
    string OwnerDepartmentNameAr,
    string? ExternalEntityNameAr,
    string SlaHealthState,
    int? WorkdaysRemaining,
    bool IsReadByMe,
    int AttachmentCount,
    bool IsDelegatedToMe = false,
    int RecipientsCount = 0,
    string? CurrentHolderNameAr = null,
    string? CurrentHolderDepartmentNameAr = null,
    RoutingMode? WaitingMode = null,
    int WaitingPendingCount = 0,
    bool CanActAsHolder = false);

public sealed record CorrespondenceRoutingDto(
    Guid Id,
    int SequenceOrder,
    Guid FromDepartmentId,
    string FromDepartmentNameAr,
    Guid ToDepartmentId,
    string ToDepartmentNameAr,
    Guid? ToSectionId,
    string? ToSectionNameAr,
    Guid? ToEmployeeId,
    string? ToEmployeeNameAr,
    bool IsPrimary,
    RoutingActionType ActionType,
    string? InstructionText,
    RoutingStatus Status,
    DateTime SentAtUtc,
    string SentHijriDate,
    DateTime? ReceivedAtUtc,
    DateTime? CompletedAtUtc,
    DateTime? StepDueDateUtc,
    int EscalationLevel,
    RoutingMode RoutingMode = RoutingMode.ExclusiveTransfer,
    Guid? ParentRoutingId = null,
    Guid? BatchGroupId = null,
    string? FromUserNameAr = null,
    string? ReceivedByUserNameAr = null,
    string? ActedOnBehalfOfNameAr = null,
    DateTime? RepliedAtUtc = null,
    string? ReplyText = null,
    string? ReturnReason = null,
    DateTime? ArchivedCopyAtUtc = null,
    bool IsOverdue = false);

public sealed record CorrespondenceNoteDto(
    Guid Id,
    Guid AuthorUserId,
    Guid AuthorDepartmentId,
    string NoteText,
    bool IsConfidential,
    bool IsOfficialDecision,
    DateTime CreatedAtUtc);

public sealed record CorrespondenceAttachmentDto(
    Guid Id,
    string OriginalFileName,
    string MimeType,
    long SizeBytes,
    string Sha256Hash,
    int PageCount,
    AttachmentScanMode ScanMode,
    bool IsPrimaryDocument,
    DateTime UploadedAtUtc,
    int VersionNumber,
    bool IsSignedImmutable = false);

public sealed record CorrespondenceHistoryDto(
    Guid Id,
    DateTime OccurredAtUtc,
    string OccurredHijriDate,
    string ActorNameAr,
    string EventType,
    string DescriptionAr);

public sealed record CorrespondenceRecipientInputDto(
    Guid ExternalEntityId,
    RecipientRole RecipientRole);

public sealed record CorrespondenceRecipientDto(
    Guid Id,
    Guid ExternalEntityId,
    string ExternalEntityNameAr,
    RecipientRole RecipientRole,
    bool IsDelivered,
    DateTimeOffset? DeliveredAtUtc,
    string? DeliveryRecipientName,
    string? DeliveryReceiptCode);

public sealed record AllowedNotifyPeerDto(
    Guid UserId,
    string FullNameAr,
    string DepartmentNameAr,
    string RelationLabelAr);

public sealed record SendScopedPeerNotificationRequestDto(
    Guid TargetUserId,
    string MessageAr,
    Guid? RelatedRoutingId = null);

public sealed record ScopedNotificationResultDto(
    Guid NoteId,
    Guid NotificationId,
    Guid TargetUserId,
    string TargetNameAr,
    DateTimeOffset SentAtUtc,
    string MessageAr);

public sealed record MarkRecipientDeliveredRequestDto(
    string? RecipientName,
    string? ReceiptCode);

public sealed record CorrespondenceDetailDto(
    Guid Id,
    string RegistryNumber,
    long SequenceNumber,
    short HijriYear,
    CorrespondenceDirection Direction,
    string ClassificationAr,
    string SourceTypeAr,
    string Subject,
    string? SummaryAr,
    string? SearchTags,
    Guid? ExternalEntityId,
    string? ExternalEntityNameAr,
    string? ExternalReferenceNumber,
    DateOnly? ExternalDocumentDate,
    DateTime RegisteredAtUtc,
    string RegisteredHijriDate,
    CorrespondenceStatus Status,
    PriorityLevel Priority,
    SecrecyLevel SecrecyLevel,
    Guid OwnerDepartmentId,
    string OwnerDepartmentNameAr,
    Guid? OwnerSectionId,
    string? OwnerSectionNameAr,
    Guid? AssignedEmployeeId,
    string? AssignedEmployeeNameAr,
    DateTime? DueDateUtc,
    string? DueDateHijri,
    string? DueDateLastChangeReason,
    int DueDateChangeCount,
    bool IsRoutingLocked,
    string? LockReason,
    bool NeedsReply,
    string ReplyStatusAr,
    bool IsDelivered,
    DateTime? DeliveredAtUtc,
    bool IsSettled,
    DateTime? SettledAtUtc,
    string? SettlementNote,
    Guid? RelatedCorrespondenceId,
    string? SignedQrPayload,
    string SlaHealthState,
    int? WorkdaysRemaining,
    IReadOnlyList<CorrespondenceRoutingDto> Routings,
    IReadOnlyList<CorrespondenceNoteDto> Notes,
    IReadOnlyList<CorrespondenceAttachmentDto> Attachments,
    IReadOnlyList<CorrespondenceHistoryDto> History,
    IReadOnlyList<CorrespondenceRecipientDto>? Recipients = null,
    Guid? CurrentHolderDepartmentId = null,
    string? CurrentHolderDepartmentNameAr = null,
    string? CurrentHolderEmployeeNameAr = null,
    RoutingMode? WaitingMode = null,
    int WaitingPendingCount = 0,
    bool CanActAsHolder = false,
    bool CanReturn = false,
    bool CanAssignInternally = false,
    Guid? ActiveCallerRoutingId = null,
    RoutingMode? ActiveCallerRoutingMode = null,
    bool CanViewFullTimeline = false);

public sealed record TimelineStepDto(
    Guid Id,
    int SequenceOrder,
    Guid? ParentRoutingId,
    Guid? BatchGroupId,
    RoutingMode RoutingMode,
    string RoutingModeLabelAr,
    RoutingStatus Status,
    string StatusLabelAr,
    string FromNameAr,
    string FromDepartmentNameAr,
    string ToNameAr,
    string ToDepartmentNameAr,
    string? ToSectionNameAr,
    string? ActedOnBehalfOfNameAr,
    string InstructionText,
    DateTimeOffset SentAtUtc,
    string SentHijriDate,
    DateTimeOffset? ReceivedAtUtc,
    string? ReceivedByNameAr,
    DateTimeOffset? StepDueDateUtc,
    bool IsOverdue,
    DateTimeOffset? RepliedAtUtc,
    string? RepliedByNameAr,
    string? ReplyText,
    string? ReturnReason,
    DateTimeOffset? ArchivedCopyAtUtc,
    string? ArchivedCopyByNameAr,
    int DepthLevel);

public sealed record CorrespondenceTimelineDto(
    Guid CorrespondenceId,
    string RegistryNumber,
    string Subject,
    CorrespondenceStatus Status,
    string CurrentStateSummaryAr,
    string? CurrentHolderNameAr,
    string? CurrentHolderDepartmentNameAr,
    bool IsWaitingForReplies,
    int PendingRepliesCount,
    bool IsWaitingForInfoArchives,
    int PendingInfoArchivesCount,
    bool IsArchived,
    bool IsOverdue,
    bool CanViewFullTimeline,
    bool CanActAsHolder,
    bool CanReturn,
    bool CanReply,
    bool CanArchiveElectronic,
    bool CanArchiveInfoCopy,
    bool CanAssignInternally,
    Guid? ActiveCallerRoutingId,
    RoutingMode? ActiveCallerRoutingMode,
    IReadOnlyList<TimelineStepDto> Steps);

public sealed record InitialRoutingTargetDto(
    Guid ToDepartmentId,
    Guid? ToSectionId,
    Guid? ToEmployeeId,
    bool IsPrimary,
    RoutingActionType ActionType,
    string? InstructionText,
    int? StepWorkdays);

public sealed record CreateCorrespondenceRequestDto(
    CorrespondenceDirection Direction,
    string ClassificationAr,
    string SourceTypeAr,
    string Subject,
    string? SummaryAr,
    string? SearchTags,
    Guid? ExternalEntityId,
    string? ExternalReferenceNumber,
    DateOnly? ExternalDocumentDate,
    PriorityLevel Priority,
    SecrecyLevel SecrecyLevel,
    Guid OwnerDepartmentId,
    Guid? OwnerSectionId,
    Guid? AssignedEmployeeId,
    int? CustomDueWorkdays,
    bool NeedsReply,
    IReadOnlyList<InitialRoutingTargetDto>? InitialRoutings,
    IReadOnlyList<CorrespondenceRecipientInputDto>? Recipients = null,
    Guid? RelatedCorrespondenceId = null);

public sealed record UpdateCorrespondenceRequestDto(
    string Subject,
    string? SummaryAr,
    string? SearchTags,
    string ClassificationAr,
    PriorityLevel Priority,
    SecrecyLevel SecrecyLevel,
    Guid? ExternalEntityId,
    string? ExternalReferenceNumber,
    DateOnly? ExternalDocumentDate,
    bool NeedsReply);

public sealed record LockRoutingRequestDto(string ReasonAr);
public sealed record ExtendDueDateRequestDto(int AdditionalWorkdays, string ReasonAr);
public sealed record ExtendDueDateResponseDto(DateTime NewDueDateUtc);
public sealed record SettleCorrespondenceRequestDto(Guid? RelatedCorrespondenceId, string? SettlementNote);
public sealed record AddNoteRequestDto(string NoteText, bool IsConfidential, bool IsOfficialDecision);

public sealed record QueueCountsDto(
    int AssignedToMe,
    int AssignedToMeUnread,
    int AssignedByMe,
    int AwaitingMyReply,
    int AwaitingOthers,
    int UnreadNotifications);

public sealed record RoutingTargetRequestDto(
    Guid ToDepartmentId,
    Guid? ToSectionId,
    Guid? ToEmployeeId,
    bool IsPrimary,
    RoutingActionType ActionType,
    string? InstructionText,
    int? StepWorkdays);

public sealed record CreateRoutingBatchRequestDto(
    Guid CorrespondenceId,
    IReadOnlyList<RoutingTargetRequestDto> Targets,
    RoutingMode Mode = RoutingMode.ExclusiveTransfer,
    Guid? ParentRoutingId = null);

public sealed record CompleteRoutingRequestDto(string? CompletionNote);
public sealed record ReplyRoutingRequestDto(string ReplyText);
public sealed record ReturnRoutingRequestDto(string ReasonAr);
public sealed record EligibleDepartmentDto(Guid DepartmentId, string NameAr, bool HasActiveManager, string? ManagerNameAr, bool AllowedForMode);

public sealed record AttachmentUploadResponseDto(
    Guid Id,
    string OriginalFileName,
    string Sha256Hash,
    long SizeBytes);

public sealed record StagingBatchDto(
    Guid Id,
    string BatchCode,
    string ScannerDeviceName,
    AttachmentScanMode ScanMode,
    int PageCount,
    string StatusAr,
    DateTime ExpiresAtUtc,
    DateTime CreatedAtUtc);

public sealed record StagingBatchPageDto(
    Guid Id,
    int PageOrder,
    string FileName,
    string MimeType,
    long SizeBytes,
    string Sha256Hash,
    int DpiResolution);

public sealed record StagingBatchDetailDto(
    StagingBatchDto Batch,
    IReadOnlyList<StagingBatchPageDto> Pages);

public sealed record CreateBatchRequestDto(string ScannerDeviceName, AttachmentScanMode ScanMode);
public sealed record CommitBatchRequestDto(Guid CorrespondenceId, bool MarkFirstAsPrimary);

public sealed record ArchiveBoxDto(
    Guid Id,
    string BoxNumber,
    string TitleAr,
    short HijriYear,
    string ShelfLocation,
    int Capacity,
    int StoredCount,
    short DisposalScheduledYearHijri,
    string StatusAr);

public sealed record CreateBoxRequestDto(
    string BoxNumber,
    string TitleAr,
    short HijriYear,
    Guid? DepartmentId,
    string ShelfLocation,
    string? AisleCode,
    string? RackCode,
    int Capacity,
    int RetentionYears);

public sealed record AssignArchiveRequestDto(
    Guid CorrespondenceId,
    Guid? ArchiveBoxId,
    string? FileCode,
    string? Notes,
    Guid? ArchiveFolderId = null);

public sealed record BoxCorrespondenceDto(
    Guid CorrespondenceId,
    string RegistryNumber,
    string Subject,
    short HijriYear,
    string FileCode,
    DateTimeOffset ArchivedAtUtc,
    int AttachmentCount,
    short RetentionExpiryHijriYear,
    string? ArchiveFolderNameAr = null);

public sealed record ArchiveFolderDto(
    Guid Id,
    Guid? ParentFolderId,
    string Code,
    string NameAr,
    Guid? DepartmentId,
    string? DepartmentNameAr,
    int DefaultRetentionYears,
    int RecordCount);

public sealed record CreateArchiveFolderRequestDto(
    Guid? ParentFolderId,
    string Code,
    string NameAr,
    Guid? DepartmentId,
    int DefaultRetentionYears = 10);

public sealed record FolderPermissionRequestDto(
    Guid? UserId,
    Guid? RoleTemplateId,
    bool CanRead,
    bool CanDeposit,
    bool CanExport);

public sealed record StatusBreakdownItemDto(CorrespondenceStatus Status, string LabelAr, int Count);
public sealed record DepartmentPerfItemDto(Guid DepartmentId, string DepartmentNameAr, int TotalCount, int SettledCount, int OverdueCount);

public sealed record DashboardSummaryDto(
    int TotalVisible,
    int InboundCount,
    int OutboundCount,
    int InternalCount,
    int OverdueCount,
    int PendingReplyCount,
    int LockedCount,
    int SettledCount,
    int UnreadCount,
    short ActiveHijriYear,
    string TodayHijriDate,
    DateTimeOffset ServerUtcNow,
    IReadOnlyList<StatusBreakdownItemDto> StatusBreakdown,
    IReadOnlyList<DepartmentPerfItemDto> DepartmentPerformance);

public sealed record SlaAnalyticsRowDto(
    Guid DepartmentId,
    string DepartmentNameAr,
    int TotalCount,
    int OverdueCount,
    int AvgElapsedHours);

public sealed record SectionDto(Guid Id, string Code, string NameAr, Guid DepartmentId);
public sealed record DepartmentDto(Guid Id, string Code, string NameAr, Guid? ParentDepartmentId, IReadOnlyList<SectionDto> Sections);

public sealed record EmployeeDto(
    Guid Id,
    string EmployeeNumber,
    string FullNameAr,
    string JobTitleAr,
    Guid DepartmentId,
    string DepartmentNameAr,
    Guid? SectionId,
    string? SectionNameAr);

public sealed record ExternalEntityDto(
    Guid Id,
    string Code,
    string NameAr,
    string EntityTypeAr,
    string? GovernorateAr,
    string? Phone,
    string? Email,
    string? AddressAr,
    bool IsActive);

public sealed record CreateExternalEntityRequestDto(
    string Code,
    string NameAr,
    string EntityTypeAr,
    string? GovernorateAr,
    string? Phone,
    string? Email,
    string? AddressAr);

public sealed record UpdateExternalEntityRequestDto(
    string NameAr,
    string EntityTypeAr,
    string? GovernorateAr,
    string? Phone,
    string? Email,
    string? AddressAr,
    bool IsActive);

public sealed record AuthorityBrandingDto(
    string CountryHeaderLine1,
    string AuthorityNameAr,
    string AuthorityShortNameAr,
    string SubUnitHeaderAr,
    string LeftHeaderTemplateAr,
    string FooterAddressLineAr,
    string FooterContactLineAr,
    string WatermarkPatternTemplate,
    string PrimaryColorHex,
    string DeepColorHex,
    string AccentGoldHex,
    bool ShowEmblemInLetterhead,
    bool ShowDividerLine,
    bool HasCustomLogo,
    string? LogoMimeType,
    string LogoETag,
    string LogoUrl,
    string MinistryHeaderLineAr = "الجهة الخارجية (أ)",
    string CountryHeaderEn = "Electronic Administration System",
    string MinistryHeaderEn = "",
    string AuthorityNameEn = "Tarasol Correspondence Management System",
    int LogoHeightMm = 29,
    double WatermarkLogoOpacity = 0.05d,
    bool ShowWatermarkLogo = true);

public sealed record ActivitySeriesPointDto(
    string LabelAr,
    int InboundCount,
    int OutboundCount,
    int InternalCount,
    int TotalCount,
    DateTime? FromUtc,
    DateTime? ToUtc,
    int? HijriMonth);

public sealed record ActivitySeriesResponseDto(
    string Period,
    short HijriYear,
    IReadOnlyList<ActivitySeriesPointDto> Points);

public sealed record LookupItemDto(Guid Id, string Category, string Code, string NameAr, int DisplayOrder);
public sealed record LetterTemplateDto(
    Guid Id,
    string Code,
    string NameAr,
    string CategoryAr,
    string BodyTemplate,
    string? FooterText,
    string? DefaultHeaderLinesJson = null,
    string? DefaultFooterText = null,
    bool ShowBarcodeByDefault = true,
    bool RequiresOfficialSeal = false,
    bool IsActive = true);
public sealed record LabelTemplateDto(
    Guid Id,
    string Code,
    string NameAr,
    int WidthMm,
    int HeightMm,
    int Dpi,
    bool IsDefault,
    string? ZplTemplate = null,
    bool IsActive = true);

public sealed record NotificationDto(
    Guid Id,
    Guid? CorrespondenceId,
    string Category,
    string TitleAr,
    string MessageAr,
    string Severity,
    bool IsRead,
    DateTime CreatedAtUtc);

public sealed record ReportDefinitionDto(
    Guid Id,
    string ReportCode,
    string GroupNameAr,
    string TitleAr,
    string DescriptionAr,
    string RequiredPermissionCode,
    bool SupportsPdf,
    bool SupportsExcel,
    bool SupportsWord,
    bool RequiresAdminApp,
    int DisplayOrder,
    bool IsActive,
    string PageOrientation = "Auto",
    bool UseAuthorityLetterhead = true,
    string? CustomSubtitleAr = null,
    string? ColumnsConfigJson = null,
    string? SignOffBlocksJson = null,
    string? AllowedRoleCodesJson = null);

public sealed record ReportFilterRequestDto
{
    public short? HijriYear { get; init; }
    public DateTime? FromUtc { get; init; }
    public DateTime? ToUtc { get; init; }
    public int? DirectionType { get; init; }
    public int? ConfidentialityLevel { get; init; }
    public int? PriorityLevel { get; init; }
    public int? Status { get; init; }
    public Guid? DepartmentId { get; init; }
    public Guid? SectionId { get; init; }
    public Guid? ExternalEntityId { get; init; }
    public Guid? CorrespondenceId { get; init; }
    public Guid? BatchId { get; init; }
    public Guid? FolderId { get; init; }
    public Guid? BoxId { get; init; }
    public Guid? LetterTemplateId { get; init; }
    public string? LetterBody { get; init; }
    public int? ExpiringWithinDays { get; init; }
    public string? LabelSize { get; init; }
    public string? RecipientTitleAr { get; init; }
    public string? LetterSubjectAr { get; init; }
    public string? SignatureFooterAr { get; init; }
    public string? CustomRightHeader { get; init; }
    public string? CustomLeftHeader { get; init; }
    public bool? ShowQrAndBarcode { get; init; }
    public string? AttachmentScope { get; init; }
    public string? CustomFooterText { get; init; }
    public bool CleanOfficialDelivery { get; init; }
    public IReadOnlyList<string>? RegistryNumbers { get; init; }
}

public sealed record AttachmentDownloadResult(
    byte[] Bytes,
    string ContentType,
    string FileName,
    string? OriginalSha256,
    string? DeliveredSha256,
    string? TraceEventCode,
    string? ForensicTraceCode);

public sealed record DlpWatermarkPolicyDto(
    string WatermarkMode,
    double GridTileOpacity,
    string WatermarkGridDensity,
    int GridCols,
    int GridRows);

public sealed record GeneratedReportFileDto(byte[] Content, string ContentType, string FileName);
public sealed record VerifyQrRequestDto(string Payload);
public sealed record VerifyQrResponseDto(bool IsValid, string? RegistryNumber, short? HijriYear, string MessageAr);

public sealed record ClientUpdatePolicyDto(
    string LatestVersion,
    string MinSupportedVersion,
    string ReleaseNotesAr,
    string UpdatesPath,
    int UpdateCheckIntervalMinutes,
    bool AllowDowngrade,
    DateTimeOffset ServerUtcNow);

public sealed record AvailableDelegationDto(
    Guid DelegationId,
    Guid DelegatorUserId,
    string DelegatorNameAr,
    string DelegatorTitleAr,
    DateTimeOffset StartDateUtc,
    DateTimeOffset EndDateUtc);

public sealed record MySignatureProfileDto(
    bool IsSigningEnabled,
    byte SigningAuthorityLevel,
    string PrintedTitleAr,
    Guid? OfficialStampId,
    string? OfficialStampNameAr,
    bool HasVisualSignature,
    string? CertificateSerial,
    SignatureCertificateStatus CertificateStatus,
    bool MustChangeSigningPin,
    int FailedPinAttempts,
    DateTimeOffset? PinLockoutEndUtc,
    DateTimeOffset? IssuedAtUtc,
    DateTimeOffset? ExpiresAtUtc,
    DateTimeOffset? RevokedAtUtc,
    string? RevocationReasonAr,
    IReadOnlyList<AvailableDelegationDto> ActiveDelegations);

public sealed record ChangeSigningPinRequestDto(string CurrentPin, string NewPin);

public sealed record SignLetterRequestDto(
    Guid? CorrespondenceId,
    Guid? LetterTemplateId,
    string? RecipientTitleAr,
    string? LetterSubjectAr,
    string LetterBody,
    string? SignatureFooterAr,
    string? CustomRightHeader,
    string? CustomLeftHeader,
    string? CustomFooterText,
    string SigningPin,
    Guid? ActingForUserId = null,
    bool IncludeOfficialStamp = true);

public sealed record SignAttachmentRequestDto(
    string SigningPin,
    Guid? ActingForUserId = null,
    bool IncludeOfficialStamp = true);

public sealed record SignDocumentResponseDto(
    Guid SignatureId,
    Guid? AttachmentId,
    Guid? CorrespondenceId,
    string CertificateSerial,
    string DocumentSha256,
    string SignatureAlgorithm,
    string SignedQrPayload,
    DateTimeOffset SignedAtUtc,
    string SignedHijriDate,
    string MessageAr);

public sealed record DigitalSignatureItemDto(
    Guid Id,
    Guid? CorrespondenceId,
    Guid? AttachmentId,
    string SignerNameAr,
    string SignerTitleAr,
    byte SigningAuthorityLevel,
    string CertificateSerial,
    Guid? ActingForUserId,
    string? ActingForNameAr,
    string DocumentSha256,
    string SignatureAlgorithm,
    DateTimeOffset SignedAtUtc,
    string SignedHijriDate,
    DigitalSignatureStatus Status,
    DateTimeOffset? RevokedAtUtc,
    string? RevocationReasonAr);

public sealed record ReissueRevokeRequestDto(string ReasonAr);

public sealed record VerifySignatureResponseDto(
    bool IsValid,
    bool Tampered,
    string StatusCode,
    string MessageAr,
    DigitalSignatureStatus? DocumentSignatureStatus,
    SignatureCertificateStatus? CurrentCertificateStatus,
    bool WasCertificateValidAtSigning,
    string? SignerNameAr,
    string? SignerTitleAr,
    string? ActingForNameAr,
    string? CertificateSerial,
    DateTimeOffset? SignedAtUtc,
    string? SignedHijriDate,
    string? DocumentSha256);

public sealed class CorrespondenceQueryFilter
{
    public CorrespondenceDirection? Direction { get; init; }
    public CorrespondenceStatus? Status { get; init; }
    public PriorityLevel? Priority { get; init; }
    public SecrecyLevel? SecrecyLevel { get; init; }
    public short? HijriYear { get; init; }
    public Guid? DepartmentId { get; init; }
    public string? Search { get; init; }
    public bool? OverdueOnly { get; init; }
    public bool? LockedOnly { get; init; }
    public bool? NeedsReplyOnly { get; init; }
    public bool? UnreadOnly { get; init; }
    public string? Queue { get; init; }
    public DateTime? FromUtc { get; init; }
    public DateTime? ToUtc { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 25;
}
