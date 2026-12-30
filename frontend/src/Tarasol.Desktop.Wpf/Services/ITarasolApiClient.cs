using Tarasol.Desktop.Wpf.Api;

namespace Tarasol.Desktop.Wpf.Services;

public interface ITarasolApiClient
{
    Task<bool> CheckHealthAsync(CancellationToken ct = default);
    Task<AuthLoginResponse> LoginAsync(string username, string password, CancellationToken ct = default);
    Task LogoutAsync(CancellationToken ct = default);
    Task ChangePasswordAsync(string currentPassword, string newPassword, CancellationToken ct = default);
    Task<CurrentUserProfileDto> GetMeAsync(CancellationToken ct = default);

    Task<DashboardSummaryDto> GetDashboardSummaryAsync(short? hijriYear = null, CancellationToken ct = default);
    Task<ActivitySeriesResponseDto> GetActivitySeriesAsync(string period = "6M", CancellationToken ct = default);
    Task<IReadOnlyList<SlaAnalyticsRowDto>> GetSlaAnalyticsAsync(short? hijriYear = null, CancellationToken ct = default);

    Task<PagedResultDto<CorrespondenceListItemDto>> GetCorrespondencesAsync(CorrespondenceQueryFilter filter, CancellationToken ct = default);
    Task<CorrespondenceDetailDto> GetCorrespondenceDetailAsync(Guid id, CancellationToken ct = default);
    Task<CorrespondenceDetailDto> CreateCorrespondenceAsync(CreateCorrespondenceRequestDto request, CancellationToken ct = default);
    Task UpdateCorrespondenceAsync(Guid id, UpdateCorrespondenceRequestDto request, CancellationToken ct = default);
    Task DeleteCorrespondenceAsync(Guid id, CancellationToken ct = default);
    Task LockCorrespondenceAsync(Guid id, string reasonAr, CancellationToken ct = default);
    Task UnlockCorrespondenceAsync(Guid id, string reasonAr, CancellationToken ct = default);
    Task<ExtendDueDateResponseDto> ExtendDueDateAsync(Guid id, int additionalWorkdays, string reasonAr, CancellationToken ct = default);
    Task DeliverCorrespondenceAsync(Guid id, CancellationToken ct = default);
    Task SettleCorrespondenceAsync(Guid id, Guid? relatedCorrespondenceId, string? settlementNote, CancellationToken ct = default);
    Task AddNoteAsync(Guid id, string noteText, bool isConfidential, bool isOfficialDecision, CancellationToken ct = default);
    Task<IReadOnlyList<AllowedNotifyPeerDto>> GetAllowedNotifyPeersAsync(Guid correspondenceId, CancellationToken ct = default);
    Task<ScopedNotificationResultDto> SendScopedPeerNotificationAsync(Guid correspondenceId, SendScopedPeerNotificationRequestDto request, CancellationToken ct = default);
    Task MarkRecipientDeliveredAsync(Guid correspondenceId, Guid recipientId, MarkRecipientDeliveredRequestDto? request = null, CancellationToken ct = default);

    Task<QueueCountsDto> GetQueueCountsAsync(CancellationToken ct = default);
    Task<IReadOnlyList<EligibleDepartmentDto>> GetEligibleTargetsAsync(RoutingMode mode = RoutingMode.ExclusiveTransfer, CancellationToken ct = default);
    Task CreateRoutingBatchAsync(CreateRoutingBatchRequestDto request, CancellationToken ct = default);
    Task ReceiveRoutingAsync(Guid routingId, CancellationToken ct = default);
    Task ReplyRoutingAsync(Guid routingId, string replyText, CancellationToken ct = default);
    Task ReturnRoutingAsync(Guid routingId, string reasonAr, CancellationToken ct = default);
    Task ArchiveRoutingCopyAsync(Guid routingId, CancellationToken ct = default);
    Task ArchiveElectronicAsync(Guid correspondenceId, CancellationToken ct = default);
    Task<CorrespondenceTimelineDto> GetCorrespondenceTimelineAsync(Guid correspondenceId, CancellationToken ct = default);
    Task CompleteRoutingAsync(Guid routingId, string? completionNote, CancellationToken ct = default);

    Task<AttachmentUploadResponseDto> UploadAttachmentAsync(Guid correspondenceId, string filePath, AttachmentScanMode scanMode, int pageCount = 1, bool isPrimary = false, CancellationToken ct = default);
    Task<(byte[] Bytes, string ContentType, string FileName)> DownloadAttachmentAsync(Guid attachmentId, CancellationToken ct = default);
    Task<AttachmentDownloadResult> DownloadStampedAttachmentAsync(Guid attachmentId, string? mode = null, CancellationToken ct = default);
    Task DeleteAttachmentAsync(Guid attachmentId, CancellationToken ct = default);

    Task<IReadOnlyList<StagingBatchDto>> GetStagingBatchesAsync(CancellationToken ct = default);
    Task<StagingBatchDto> CreateStagingBatchAsync(string scannerDeviceName, AttachmentScanMode scanMode, CancellationToken ct = default);
    Task<StagingBatchDetailDto> GetStagingBatchDetailAsync(Guid batchId, CancellationToken ct = default);
    Task<StagingBatchPageDto> UploadStagingPageAsync(Guid batchId, string filePath, int dpiResolution = 200, CancellationToken ct = default);
    Task DeleteStagingBatchAsync(Guid batchId, CancellationToken ct = default);
    Task CommitStagingBatchAsync(Guid batchId, Guid correspondenceId, bool markFirstAsPrimary, CancellationToken ct = default);

    Task<IReadOnlyList<ArchiveBoxDto>> GetArchiveBoxesAsync(short? hijriYear = null, CancellationToken ct = default);
    Task<IReadOnlyList<BoxCorrespondenceDto>> GetBoxCorrespondencesAsync(Guid boxId, CancellationToken ct = default);
    Task<ArchiveBoxDto> CreateArchiveBoxAsync(CreateBoxRequestDto request, CancellationToken ct = default);
    Task AssignArchiveAsync(AssignArchiveRequestDto request, CancellationToken ct = default);
    Task<IReadOnlyList<ArchiveFolderDto>> GetArchiveFoldersAsync(CancellationToken ct = default);
    Task<ArchiveFolderDto> CreateArchiveFolderAsync(CreateArchiveFolderRequestDto request, CancellationToken ct = default);
    Task<IReadOnlyList<BoxCorrespondenceDto>> GetFolderCorrespondencesAsync(Guid folderId, CancellationToken ct = default);
    Task AddFolderPermissionAsync(Guid folderId, FolderPermissionRequestDto request, CancellationToken ct = default);

    Task<IReadOnlyList<DepartmentDto>> GetDepartmentsAsync(CancellationToken ct = default);
    Task<IReadOnlyList<EmployeeDto>> GetEmployeesAsync(Guid? departmentId = null, bool inboxEligibleOnly = false, CancellationToken ct = default);
    Task<IReadOnlyList<ExternalEntityDto>> GetExternalEntitiesAsync(string? search = null, CancellationToken ct = default);
    Task<ExternalEntityDto> CreateExternalEntityAsync(CreateExternalEntityRequestDto request, CancellationToken ct = default);
    Task UpdateExternalEntityAsync(Guid id, UpdateExternalEntityRequestDto request, CancellationToken ct = default);
    Task<IReadOnlyList<LookupItemDto>> GetLookupsAsync(string? category = null, CancellationToken ct = default);
    Task<IReadOnlyList<LetterTemplateDto>> GetLetterTemplatesAsync(CancellationToken ct = default);
    Task<IReadOnlyList<LabelTemplateDto>> GetLabelTemplatesAsync(CancellationToken ct = default);
    Task<AuthorityBrandingDto> GetBrandingAsync(CancellationToken ct = default);
    Task<byte[]> GetBrandingLogoAsync(CancellationToken ct = default);

    Task<IReadOnlyList<NotificationDto>> GetNotificationsAsync(bool unreadOnly = false, CancellationToken ct = default);
    Task MarkNotificationReadAsync(Guid id, CancellationToken ct = default);
    Task MarkAllNotificationsReadAsync(CancellationToken ct = default);

    Task<IReadOnlyList<ReportDefinitionDto>> GetReportDefinitionsAsync(CancellationToken ct = default);
    Task<GeneratedReportFileDto> GenerateReportAsync(string reportCode, ReportOutputFormat format, ReportFilterRequestDto? filters = null, CancellationToken ct = default);
    Task<byte[]> GetCode128PngAsync(Guid correspondenceId, CancellationToken ct = default);
    Task<byte[]> GetQrPngAsync(Guid correspondenceId, CancellationToken ct = default);
    Task<string> GetZplLabelAsync(Guid correspondenceId, string sizeCode = "LBL-50X25", CancellationToken ct = default);
    Task<VerifyQrResponseDto> VerifyQrAsync(string payload, bool rejectForged = false, CancellationToken ct = default);
    Task<DlpWatermarkPolicyDto> GetDlpPolicyAsync(CancellationToken ct = default);
    Task<MySignatureProfileDto> GetMySignatureProfileAsync(CancellationToken ct = default);
    Task UploadMyVisualSignatureAsync(byte[] pngBytes, string fileName = "signature.png", CancellationToken ct = default);
    Task<byte[]?> GetMyVisualSignatureImageAsync(CancellationToken ct = default);
    Task<byte[]?> GetOfficialStampImageAsync(Guid stampId, CancellationToken ct = default);
    Task ChangeMySigningPinAsync(string currentPin, string newPin, CancellationToken ct = default);
    Task<SignDocumentResponseDto> SignLetterAsync(SignLetterRequestDto req, CancellationToken ct = default);
    Task<SignDocumentResponseDto> SignAttachmentAsync(Guid attachmentId, SignAttachmentRequestDto req, CancellationToken ct = default);
    Task<IReadOnlyList<DigitalSignatureItemDto>> GetCorrespondenceSignaturesAsync(Guid correspondenceId, CancellationToken ct = default);
    Task ReissueRevokeSignaturesAsync(Guid correspondenceId, string reasonAr, CancellationToken ct = default);
    Task<byte[]> DownloadSignedPdfAsync(Guid signatureId, CancellationToken ct = default);
    Task<AttachmentDownloadResult> DownloadStampedSignedPdfAsync(Guid signatureId, string mode, CancellationToken ct = default);
    Task<VerifySignatureResponseDto> VerifySignedDocumentAsync(string? pdfFilePath, string? qrPayload = null, CancellationToken ct = default);
    Task<ClientUpdatePolicyDto?> GetClientUpdatePolicyAsync(CancellationToken ct = default);
}
