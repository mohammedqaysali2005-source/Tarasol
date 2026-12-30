using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Tarasol.Desktop.Wpf.Api;

namespace Tarasol.Desktop.Wpf.Services;

/// <summary>
/// Typed HTTP REST client aligned with contracts/openapi.json without linking backend assemblies.
/// </summary>
public sealed class TarasolApiClient : ITarasolApiClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly HttpClient _http;
    private readonly ISessionContext _session;

    public TarasolApiClient(HttpClient http, ISessionContext session)
    {
        _http = http;
        _session = session;
    }

    public async Task<bool> CheckHealthAsync(CancellationToken ct = default)
    {
        try
        {
            using var resp = await _http.GetAsync("/health", ct);
            if (resp.IsSuccessStatusCode)
            {
                return true;
            }

            // If /health returns 503 (e.g. disk warning threshold in dev) while the API itself is reachable,
            // verify /api/setup/status so the login screen stays online and loads institution branding.
            using var statusResp = await _http.GetAsync("/api/setup/status", ct);
            return statusResp.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }

    public async Task<AuthLoginResponse> LoginAsync(string username, string password, CancellationToken ct = default)
    {
        var req = new AuthLoginRequest(username.Trim(), password, "DesktopWpf", Environment.MachineName);
        using var resp = await _http.PostAsJsonAsync("/api/auth/login", req, JsonOptions, ct);
        await EnsureSuccessAsync(resp, ct);
        var auth = await resp.Content.ReadFromJsonAsync<AuthLoginResponse>(JsonOptions, ct)
            ?? throw new TarasolApiException(resp.StatusCode, "استجابة تسجيل الدخول غير مكتملة.");
        _session.SetLoginSession(auth);
        return auth;
    }

    public async Task LogoutAsync(CancellationToken ct = default)
    {
        try
        {
            using var resp = await _http.PostAsync("/api/auth/logout", content: null, ct);
        }
        catch
        {
            // Local session must be cleared even if server call fails
        }
        finally
        {
            _session.Clear();
        }
    }

    public async Task ChangePasswordAsync(string currentPassword, string newPassword, CancellationToken ct = default)
    {
        using var resp = await _http.PostAsJsonAsync("/api/auth/change-password", new ChangePasswordRequest(currentPassword, newPassword), JsonOptions, ct);
        await EnsureSuccessAsync(resp, ct);
        var profile = await GetMeAsync(ct);
        _session.UpdateProfile(profile);
    }

    public async Task<CurrentUserProfileDto> GetMeAsync(CancellationToken ct = default)
    {
        var me = await GetAsync<CurrentUserProfileDto>("/api/auth/me", ct);
        _session.UpdateProfile(me);
        return me;
    }

    public async Task<DashboardSummaryDto> GetDashboardSummaryAsync(short? hijriYear = null, CancellationToken ct = default)
    {
        var url = hijriYear.HasValue ? $"/api/dashboard/summary?hijriYear={hijriYear.Value}" : "/api/dashboard/summary";
        var summary = await GetAsync<DashboardSummaryDto>(url, ct);
        _session.SyncServerClock(summary.ServerUtcNow, summary.TodayHijriDate, summary.ActiveHijriYear);
        return summary;
    }

    public Task<ActivitySeriesResponseDto> GetActivitySeriesAsync(string period = "6M", CancellationToken ct = default)
    {
        var normalized = string.IsNullOrWhiteSpace(period) ? "6M" : period.Trim();
        return GetAsync<ActivitySeriesResponseDto>($"/api/dashboard/activity-series?period={Uri.EscapeDataString(normalized)}", ct);
    }

    public Task<IReadOnlyList<SlaAnalyticsRowDto>> GetSlaAnalyticsAsync(short? hijriYear = null, CancellationToken ct = default)
    {
        var url = hijriYear.HasValue ? $"/api/analytics/sla?hijriYear={hijriYear.Value}" : "/api/analytics/sla";
        return GetAsync<IReadOnlyList<SlaAnalyticsRowDto>>(url, ct);
    }

    public Task<PagedResultDto<CorrespondenceListItemDto>> GetCorrespondencesAsync(CorrespondenceQueryFilter filter, CancellationToken ct = default)
    {
        var qs = new List<string>
        {
            $"page={Math.Max(1, filter.Page)}",
            $"pageSize={Math.Clamp(filter.PageSize, 5, 100)}"
        };
        if (filter.Direction.HasValue) qs.Add($"direction={(int)filter.Direction.Value}");
        if (filter.Status.HasValue) qs.Add($"status={(int)filter.Status.Value}");
        if (filter.Priority.HasValue) qs.Add($"priority={(int)filter.Priority.Value}");
        if (filter.SecrecyLevel.HasValue) qs.Add($"secrecyLevel={(int)filter.SecrecyLevel.Value}");
        if (filter.HijriYear.HasValue) qs.Add($"hijriYear={filter.HijriYear.Value}");
        if (filter.DepartmentId.HasValue) qs.Add($"departmentId={filter.DepartmentId.Value}");
        if (!string.IsNullOrWhiteSpace(filter.Search)) qs.Add($"search={Uri.EscapeDataString(filter.Search.Trim())}");
        if (filter.OverdueOnly == true) qs.Add("overdueOnly=true");
        if (filter.LockedOnly == true) qs.Add("lockedOnly=true");
        if (filter.NeedsReplyOnly == true) qs.Add("needsReplyOnly=true");
        if (filter.UnreadOnly == true) qs.Add("unreadOnly=true");
        if (!string.IsNullOrWhiteSpace(filter.Queue)) qs.Add($"queue={Uri.EscapeDataString(filter.Queue)}");
        if (filter.FromUtc.HasValue) qs.Add($"fromUtc={Uri.EscapeDataString(filter.FromUtc.Value.ToString("O"))}");
        if (filter.ToUtc.HasValue) qs.Add($"toUtc={Uri.EscapeDataString(filter.ToUtc.Value.ToString("O"))}");

        return GetAsync<PagedResultDto<CorrespondenceListItemDto>>($"/api/correspondences?{string.Join("&", qs)}", ct);
    }

    public Task<CorrespondenceDetailDto> GetCorrespondenceDetailAsync(Guid id, CancellationToken ct = default) =>
        GetAsync<CorrespondenceDetailDto>($"/api/correspondences/{id}", ct);

    public async Task<CorrespondenceDetailDto> CreateCorrespondenceAsync(CreateCorrespondenceRequestDto request, CancellationToken ct = default)
    {
        using var resp = await _http.PostAsJsonAsync("/api/correspondences", request, JsonOptions, ct);
        await EnsureSuccessAsync(resp, ct);
        return (await resp.Content.ReadFromJsonAsync<CorrespondenceDetailDto>(JsonOptions, ct))!;
    }

    public async Task UpdateCorrespondenceAsync(Guid id, UpdateCorrespondenceRequestDto request, CancellationToken ct = default)
    {
        using var resp = await _http.PutAsJsonAsync($"/api/correspondences/{id}", request, JsonOptions, ct);
        await EnsureSuccessAsync(resp, ct);
    }

    public async Task DeleteCorrespondenceAsync(Guid id, CancellationToken ct = default)
    {
        using var resp = await _http.DeleteAsync($"/api/correspondences/{id}", ct);
        await EnsureSuccessAsync(resp, ct);
    }

    public async Task LockCorrespondenceAsync(Guid id, string reasonAr, CancellationToken ct = default)
    {
        using var resp = await _http.PostAsJsonAsync($"/api/correspondences/{id}/lock", new LockRoutingRequestDto(reasonAr), JsonOptions, ct);
        await EnsureSuccessAsync(resp, ct);
    }

    public async Task UnlockCorrespondenceAsync(Guid id, string reasonAr, CancellationToken ct = default)
    {
        using var resp = await _http.PostAsJsonAsync($"/api/correspondences/{id}/unlock", new LockRoutingRequestDto(reasonAr), JsonOptions, ct);
        await EnsureSuccessAsync(resp, ct);
    }

    public async Task<ExtendDueDateResponseDto> ExtendDueDateAsync(Guid id, int additionalWorkdays, string reasonAr, CancellationToken ct = default)
    {
        using var resp = await _http.PostAsJsonAsync($"/api/correspondences/{id}/due-date", new ExtendDueDateRequestDto(additionalWorkdays, reasonAr), JsonOptions, ct);
        await EnsureSuccessAsync(resp, ct);
        return (await resp.Content.ReadFromJsonAsync<ExtendDueDateResponseDto>(JsonOptions, ct))!;
    }

    public async Task DeliverCorrespondenceAsync(Guid id, CancellationToken ct = default)
    {
        using var resp = await _http.PostAsync($"/api/correspondences/{id}/deliver", null, ct);
        await EnsureSuccessAsync(resp, ct);
    }

    public Task<IReadOnlyList<AllowedNotifyPeerDto>> GetAllowedNotifyPeersAsync(Guid correspondenceId, CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<AllowedNotifyPeerDto>>($"/api/correspondences/{correspondenceId}/allowed-notify-peers", ct);

    public async Task<ScopedNotificationResultDto> SendScopedPeerNotificationAsync(Guid correspondenceId, SendScopedPeerNotificationRequestDto request, CancellationToken ct = default)
    {
        using var resp = await _http.PostAsJsonAsync($"/api/correspondences/{correspondenceId}/notify-peer", request, JsonOptions, ct);
        await EnsureSuccessAsync(resp, ct);
        return (await resp.Content.ReadFromJsonAsync<ScopedNotificationResultDto>(JsonOptions, ct))!;
    }

    public async Task MarkRecipientDeliveredAsync(Guid correspondenceId, Guid recipientId, MarkRecipientDeliveredRequestDto? request = null, CancellationToken ct = default)
    {
        using var resp = await _http.PostAsJsonAsync($"/api/correspondences/{correspondenceId}/recipients/{recipientId}/deliver", request ?? new MarkRecipientDeliveredRequestDto(null, null), JsonOptions, ct);
        await EnsureSuccessAsync(resp, ct);
    }

    public async Task SettleCorrespondenceAsync(Guid id, Guid? relatedCorrespondenceId, string? settlementNote, CancellationToken ct = default)
    {
        using var resp = await _http.PostAsJsonAsync($"/api/correspondences/{id}/settle", new SettleCorrespondenceRequestDto(relatedCorrespondenceId, settlementNote), JsonOptions, ct);
        await EnsureSuccessAsync(resp, ct);
    }

    public async Task AddNoteAsync(Guid id, string noteText, bool isConfidential, bool isOfficialDecision, CancellationToken ct = default)
    {
        using var resp = await _http.PostAsJsonAsync($"/api/correspondences/{id}/notes", new AddNoteRequestDto(noteText, isConfidential, isOfficialDecision), JsonOptions, ct);
        await EnsureSuccessAsync(resp, ct);
    }

    public async Task<QueueCountsDto> GetQueueCountsAsync(CancellationToken ct = default)
    {
        var counts = await GetAsync<QueueCountsDto>("/api/routings/queues", ct);
        _session.UpdateQueueCounts(counts);
        return counts;
    }

    public Task<IReadOnlyList<EligibleDepartmentDto>> GetEligibleTargetsAsync(RoutingMode mode = RoutingMode.ExclusiveTransfer, CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<EligibleDepartmentDto>>($"/api/routings/eligible-targets?mode={(int)mode}", ct);

    public async Task CreateRoutingBatchAsync(CreateRoutingBatchRequestDto request, CancellationToken ct = default)
    {
        using var resp = await _http.PostAsJsonAsync("/api/routings/batch", request, JsonOptions, ct);
        await EnsureSuccessAsync(resp, ct);
    }

    public async Task ReceiveRoutingAsync(Guid routingId, CancellationToken ct = default)
    {
        using var resp = await _http.PostAsync($"/api/routings/{routingId}/receive", null, ct);
        await EnsureSuccessAsync(resp, ct);
    }

    public async Task ReplyRoutingAsync(Guid routingId, string replyText, CancellationToken ct = default)
    {
        using var resp = await _http.PostAsJsonAsync($"/api/routings/{routingId}/reply", new ReplyRoutingRequestDto(replyText), JsonOptions, ct);
        await EnsureSuccessAsync(resp, ct);
    }

    public async Task ReturnRoutingAsync(Guid routingId, string reasonAr, CancellationToken ct = default)
    {
        using var resp = await _http.PostAsJsonAsync($"/api/routings/{routingId}/return", new ReturnRoutingRequestDto(reasonAr), JsonOptions, ct);
        await EnsureSuccessAsync(resp, ct);
    }

    public async Task ArchiveRoutingCopyAsync(Guid routingId, CancellationToken ct = default)
    {
        using var resp = await _http.PostAsync($"/api/routings/{routingId}/archive-copy", null, ct);
        await EnsureSuccessAsync(resp, ct);
    }

    public async Task ArchiveElectronicAsync(Guid correspondenceId, CancellationToken ct = default)
    {
        using var resp = await _http.PostAsync($"/api/correspondences/{correspondenceId}/archive-electronic", null, ct);
        await EnsureSuccessAsync(resp, ct);
    }

    public Task<CorrespondenceTimelineDto> GetCorrespondenceTimelineAsync(Guid correspondenceId, CancellationToken ct = default) =>
        GetAsync<CorrespondenceTimelineDto>($"/api/correspondences/{correspondenceId}/timeline", ct);

    public async Task CompleteRoutingAsync(Guid routingId, string? completionNote, CancellationToken ct = default)
    {
        using var resp = await _http.PostAsJsonAsync($"/api/routings/{routingId}/complete", new CompleteRoutingRequestDto(completionNote), JsonOptions, ct);
        await EnsureSuccessAsync(resp, ct);
    }

    public async Task<AttachmentUploadResponseDto> UploadAttachmentAsync(
        Guid correspondenceId,
        string filePath,
        AttachmentScanMode scanMode,
        int pageCount = 1,
        bool isPrimary = false,
        CancellationToken ct = default)
    {
        using var form = new MultipartFormDataContent();
        await using var stream = File.OpenRead(filePath);
        using var fileContent = new StreamContent(stream);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue(GuessMimeType(filePath));
        form.Add(fileContent, "file", Path.GetFileName(filePath));

        var url = $"/api/attachments/correspondences/{correspondenceId}?scanMode={(int)scanMode}&pageCount={pageCount}&isPrimaryDocument={(isPrimary ? "true" : "false")}";
        using var resp = await _http.PostAsync(url, form, ct);
        await EnsureSuccessAsync(resp, ct);
        return (await resp.Content.ReadFromJsonAsync<AttachmentUploadResponseDto>(JsonOptions, ct))!;
    }

    public async Task<(byte[] Bytes, string ContentType, string FileName)> DownloadAttachmentAsync(Guid attachmentId, CancellationToken ct = default)
    {
        var result = await DownloadStampedAttachmentAsync(attachmentId, null, ct);
        return (result.Bytes, result.ContentType, result.FileName);
    }

    public async Task<AttachmentDownloadResult> DownloadStampedAttachmentAsync(Guid attachmentId, string? mode = null, CancellationToken ct = default)
    {
        var url = string.IsNullOrWhiteSpace(mode)
            ? $"/api/attachments/{attachmentId}/download"
            : $"/api/attachments/{attachmentId}/download?mode={Uri.EscapeDataString(mode)}";
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.TryAddWithoutValidation("X-Tarasol-Client-Host", Environment.MachineName);
        using var resp = await _http.SendAsync(req, ct);
        await EnsureSuccessAsync(resp, ct);
        var bytes = await resp.Content.ReadAsByteArrayAsync(ct);
        var contentType = resp.Content.Headers.ContentType?.MediaType ?? "application/octet-stream";
        var fileName = ExtractFileName(resp, $"attachment-{attachmentId:N}.bin");

        var origSha = resp.Headers.TryGetValues("X-Tarasol-Original-Sha256", out var vOrig) ? vOrig.FirstOrDefault() : null;
        var delivSha = resp.Headers.TryGetValues("X-Tarasol-Delivered-Sha256", out var vDeliv) ? vDeliv.FirstOrDefault() : null;
        var traceEvent = resp.Headers.TryGetValues("X-Tarasol-Trace-Event", out var vEvt) ? vEvt.FirstOrDefault() : null;
        var forensicCode = resp.Headers.TryGetValues("X-Tarasol-Forensic-Code", out var vCode) ? vCode.FirstOrDefault() : null;

        return new AttachmentDownloadResult(bytes, contentType, fileName, origSha, delivSha, traceEvent, forensicCode);
    }

    public async Task DeleteAttachmentAsync(Guid attachmentId, CancellationToken ct = default)
    {
        using var resp = await _http.DeleteAsync($"/api/attachments/{attachmentId}", ct);
        await EnsureSuccessAsync(resp, ct);
    }

    public Task<IReadOnlyList<StagingBatchDto>> GetStagingBatchesAsync(CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<StagingBatchDto>>("/api/staging-batches", ct);

    public async Task<StagingBatchDto> CreateStagingBatchAsync(string scannerDeviceName, AttachmentScanMode scanMode, CancellationToken ct = default)
    {
        using var resp = await _http.PostAsJsonAsync("/api/staging-batches", new CreateBatchRequestDto(scannerDeviceName, scanMode), JsonOptions, ct);
        await EnsureSuccessAsync(resp, ct);
        return (await resp.Content.ReadFromJsonAsync<StagingBatchDto>(JsonOptions, ct))!;
    }

    public Task<StagingBatchDetailDto> GetStagingBatchDetailAsync(Guid batchId, CancellationToken ct = default) =>
        GetAsync<StagingBatchDetailDto>($"/api/staging-batches/{batchId}", ct);

    public async Task<StagingBatchPageDto> UploadStagingPageAsync(Guid batchId, string filePath, int dpiResolution = 200, CancellationToken ct = default)
    {
        using var form = new MultipartFormDataContent();
        await using var stream = File.OpenRead(filePath);
        using var fileContent = new StreamContent(stream);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue(GuessMimeType(filePath));
        form.Add(fileContent, "file", Path.GetFileName(filePath));

        using var resp = await _http.PostAsync($"/api/staging-batches/{batchId}/pages?dpiResolution={dpiResolution}", form, ct);
        await EnsureSuccessAsync(resp, ct);
        return (await resp.Content.ReadFromJsonAsync<StagingBatchPageDto>(JsonOptions, ct))!;
    }

    public async Task DeleteStagingBatchAsync(Guid batchId, CancellationToken ct = default)
    {
        using var resp = await _http.DeleteAsync($"/api/staging-batches/{batchId}", ct);
        await EnsureSuccessAsync(resp, ct);
    }

    public async Task CommitStagingBatchAsync(Guid batchId, Guid correspondenceId, bool markFirstAsPrimary, CancellationToken ct = default)
    {
        using var resp = await _http.PostAsJsonAsync($"/api/staging-batches/{batchId}/commit", new CommitBatchRequestDto(correspondenceId, markFirstAsPrimary), JsonOptions, ct);
        await EnsureSuccessAsync(resp, ct);
    }

    public Task<IReadOnlyList<ArchiveBoxDto>> GetArchiveBoxesAsync(short? hijriYear = null, CancellationToken ct = default)
    {
        var url = hijriYear.HasValue ? $"/api/archive/boxes?hijriYear={hijriYear.Value}" : "/api/archive/boxes";
        return GetAsync<IReadOnlyList<ArchiveBoxDto>>(url, ct);
    }

    public Task<IReadOnlyList<BoxCorrespondenceDto>> GetBoxCorrespondencesAsync(Guid boxId, CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<BoxCorrespondenceDto>>($"/api/archive/boxes/{boxId}/correspondences", ct);

    public async Task<ArchiveBoxDto> CreateArchiveBoxAsync(CreateBoxRequestDto request, CancellationToken ct = default)
    {
        using var resp = await _http.PostAsJsonAsync("/api/archive/boxes", request, JsonOptions, ct);
        await EnsureSuccessAsync(resp, ct);
        return (await resp.Content.ReadFromJsonAsync<ArchiveBoxDto>(JsonOptions, ct))!;
    }

    public async Task AssignArchiveAsync(AssignArchiveRequestDto request, CancellationToken ct = default)
    {
        using var resp = await _http.PostAsJsonAsync("/api/archive/assign", request, JsonOptions, ct);
        await EnsureSuccessAsync(resp, ct);
    }

    public Task<IReadOnlyList<ArchiveFolderDto>> GetArchiveFoldersAsync(CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<ArchiveFolderDto>>("/api/archive/folders", ct);

    public async Task<ArchiveFolderDto> CreateArchiveFolderAsync(CreateArchiveFolderRequestDto request, CancellationToken ct = default)
    {
        using var resp = await _http.PostAsJsonAsync("/api/archive/folders", request, JsonOptions, ct);
        await EnsureSuccessAsync(resp, ct);
        return (await resp.Content.ReadFromJsonAsync<ArchiveFolderDto>(JsonOptions, ct))!;
    }

    public Task<IReadOnlyList<BoxCorrespondenceDto>> GetFolderCorrespondencesAsync(Guid folderId, CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<BoxCorrespondenceDto>>($"/api/archive/folders/{folderId}/correspondences", ct);

    public async Task AddFolderPermissionAsync(Guid folderId, FolderPermissionRequestDto request, CancellationToken ct = default)
    {
        using var resp = await _http.PostAsJsonAsync($"/api/archive/folders/{folderId}/permissions", request, JsonOptions, ct);
        await EnsureSuccessAsync(resp, ct);
    }

    public Task<IReadOnlyList<DepartmentDto>> GetDepartmentsAsync(CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<DepartmentDto>>("/api/directory/departments", ct);

    public Task<IReadOnlyList<EmployeeDto>> GetEmployeesAsync(Guid? departmentId = null, bool inboxEligibleOnly = false, CancellationToken ct = default)
    {
        var qs = new List<string>();
        if (departmentId.HasValue) qs.Add($"departmentId={departmentId.Value}");
        if (inboxEligibleOnly) qs.Add("inboxEligibleOnly=true");
        var url = qs.Count > 0 ? $"/api/directory/employees?{string.Join("&", qs)}" : "/api/directory/employees";
        return GetAsync<IReadOnlyList<EmployeeDto>>(url, ct);
    }

    public Task<IReadOnlyList<ExternalEntityDto>> GetExternalEntitiesAsync(string? search = null, CancellationToken ct = default)
    {
        var url = string.IsNullOrWhiteSpace(search)
            ? "/api/directory/external-entities"
            : $"/api/directory/external-entities?search={Uri.EscapeDataString(search.Trim())}";
        return GetAsync<IReadOnlyList<ExternalEntityDto>>(url, ct);
    }

    public async Task<ExternalEntityDto> CreateExternalEntityAsync(CreateExternalEntityRequestDto request, CancellationToken ct = default)
    {
        using var resp = await _http.PostAsJsonAsync("/api/directory/external-entities", request, JsonOptions, ct);
        await EnsureSuccessAsync(resp, ct);
        return (await resp.Content.ReadFromJsonAsync<ExternalEntityDto>(JsonOptions, ct))!;
    }

    public async Task UpdateExternalEntityAsync(Guid id, UpdateExternalEntityRequestDto request, CancellationToken ct = default)
    {
        using var resp = await _http.PutAsJsonAsync($"/api/directory/external-entities/{id}", request, JsonOptions, ct);
        await EnsureSuccessAsync(resp, ct);
    }

    public Task<IReadOnlyList<LookupItemDto>> GetLookupsAsync(string? category = null, CancellationToken ct = default)
    {
        var url = string.IsNullOrWhiteSpace(category)
            ? "/api/directory/lookups"
            : $"/api/directory/lookups?category={Uri.EscapeDataString(category)}";
        return GetAsync<IReadOnlyList<LookupItemDto>>(url, ct);
    }

    public Task<IReadOnlyList<LetterTemplateDto>> GetLetterTemplatesAsync(CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<LetterTemplateDto>>("/api/directory/letter-templates", ct);

    public Task<IReadOnlyList<LabelTemplateDto>> GetLabelTemplatesAsync(CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<LabelTemplateDto>>("/api/directory/label-templates", ct);

    public Task<AuthorityBrandingDto> GetBrandingAsync(CancellationToken ct = default) =>
        GetAsync<AuthorityBrandingDto>("/api/directory/branding", ct);

    public async Task<DlpWatermarkPolicyDto> GetDlpPolicyAsync(CancellationToken ct = default) =>
        await GetAsync<DlpWatermarkPolicyDto>("/api/directory/dlp-policy", ct);

    public async Task<byte[]> GetBrandingLogoAsync(CancellationToken ct = default)
    {
        using var resp = await _http.GetAsync("/api/directory/branding/logo", ct);
        await EnsureSuccessAsync(resp, ct);
        return await resp.Content.ReadAsByteArrayAsync(ct);
    }

    public Task<IReadOnlyList<NotificationDto>> GetNotificationsAsync(bool unreadOnly = false, CancellationToken ct = default)
    {
        var url = unreadOnly ? "/api/notifications?unreadOnly=true" : "/api/notifications";
        return GetAsync<IReadOnlyList<NotificationDto>>(url, ct);
    }

    public async Task MarkNotificationReadAsync(Guid id, CancellationToken ct = default)
    {
        using var resp = await _http.PostAsync($"/api/notifications/{id}/read", null, ct);
        await EnsureSuccessAsync(resp, ct);
    }

    public async Task MarkAllNotificationsReadAsync(CancellationToken ct = default)
    {
        using var resp = await _http.PostAsync("/api/notifications/read-all", null, ct);
        await EnsureSuccessAsync(resp, ct);
    }

    public Task<IReadOnlyList<ReportDefinitionDto>> GetReportDefinitionsAsync(CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<ReportDefinitionDto>>("/api/reports/definitions", ct);

    public async Task<GeneratedReportFileDto> GenerateReportAsync(string reportCode, ReportOutputFormat format, ReportFilterRequestDto? filters = null, CancellationToken ct = default)
    {
        using var resp = await _http.PostAsJsonAsync($"/api/reports/{Uri.EscapeDataString(reportCode)}/generate?format={(int)format}", filters ?? new ReportFilterRequestDto(), JsonOptions, ct);
        await EnsureSuccessAsync(resp, ct);
        var bytes = await resp.Content.ReadAsByteArrayAsync(ct);
        var contentType = resp.Content.Headers.ContentType?.MediaType ?? "application/pdf";
        var fileName = ExtractFileName(resp, $"{reportCode}.pdf");
        return new GeneratedReportFileDto(bytes, contentType, fileName);
    }

    public async Task<byte[]> GetCode128PngAsync(Guid correspondenceId, CancellationToken ct = default)
    {
        using var resp = await _http.GetAsync($"/api/reports/barcodes/correspondences/{correspondenceId}/code128.png", ct);
        await EnsureSuccessAsync(resp, ct);
        return await resp.Content.ReadAsByteArrayAsync(ct);
    }

    public async Task<byte[]> GetQrPngAsync(Guid correspondenceId, CancellationToken ct = default)
    {
        using var resp = await _http.GetAsync($"/api/reports/barcodes/correspondences/{correspondenceId}/qr.png", ct);
        await EnsureSuccessAsync(resp, ct);
        return await resp.Content.ReadAsByteArrayAsync(ct);
    }

    public async Task<string> GetZplLabelAsync(Guid correspondenceId, string sizeCode = "LBL-50X25", CancellationToken ct = default)
    {
        using var resp = await _http.GetAsync($"/api/reports/barcodes/correspondences/{correspondenceId}/label-zpl?sizeCode={Uri.EscapeDataString(sizeCode)}", ct);
        await EnsureSuccessAsync(resp, ct);
        return await resp.Content.ReadAsStringAsync(ct);
    }

    public async Task<VerifyQrResponseDto> VerifyQrAsync(string payload, bool rejectForged = false, CancellationToken ct = default)
    {
        using var resp = await _http.PostAsJsonAsync($"/api/reports/barcodes/verify-qr?rejectForged={(rejectForged ? "true" : "false")}", new VerifyQrRequestDto(payload), JsonOptions, ct);
        await EnsureSuccessAsync(resp, ct);
        return (await resp.Content.ReadFromJsonAsync<VerifyQrResponseDto>(JsonOptions, ct))!;
    }

    public Task<MySignatureProfileDto> GetMySignatureProfileAsync(CancellationToken ct = default) =>
        GetAsync<MySignatureProfileDto>("/api/signatures/me", ct);

    public async Task UploadMyVisualSignatureAsync(byte[] pngBytes, string fileName = "signature.png", CancellationToken ct = default)
    {
        using var form = new MultipartFormDataContent();
        var fileContent = new ByteArrayContent(pngBytes);
        fileContent.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/png");
        form.Add(fileContent, "file", fileName);
        using var resp = await _http.PostAsync("/api/signatures/me/visual-signature", form, ct);
        await EnsureSuccessAsync(resp, ct);
    }

    public async Task<byte[]?> GetMyVisualSignatureImageAsync(CancellationToken ct = default)
    {
        using var resp = await _http.GetAsync("/api/signatures/me/visual-signature/image", ct);
        if (resp.StatusCode == HttpStatusCode.NotFound) return null;
        await EnsureSuccessAsync(resp, ct);
        return await resp.Content.ReadAsByteArrayAsync(ct);
    }

    public async Task<byte[]?> GetOfficialStampImageAsync(Guid stampId, CancellationToken ct = default)
    {
        using var resp = await _http.GetAsync($"/api/signatures/stamps/{stampId}/image", ct);
        if (resp.StatusCode == HttpStatusCode.NotFound) return null;
        await EnsureSuccessAsync(resp, ct);
        return await resp.Content.ReadAsByteArrayAsync(ct);
    }

    public async Task ChangeMySigningPinAsync(string currentPin, string newPin, CancellationToken ct = default)
    {
        using var resp = await _http.PostAsJsonAsync("/api/signatures/me/change-pin", new ChangeSigningPinRequestDto(currentPin, newPin), JsonOptions, ct);
        await EnsureSuccessAsync(resp, ct);
    }

    public async Task<SignDocumentResponseDto> SignLetterAsync(SignLetterRequestDto req, CancellationToken ct = default)
    {
        using var resp = await _http.PostAsJsonAsync("/api/signatures/sign-letter", req, JsonOptions, ct);
        await EnsureSuccessAsync(resp, ct);
        return (await resp.Content.ReadFromJsonAsync<SignDocumentResponseDto>(JsonOptions, ct))!;
    }

    public async Task<SignDocumentResponseDto> SignAttachmentAsync(Guid attachmentId, SignAttachmentRequestDto req, CancellationToken ct = default)
    {
        using var resp = await _http.PostAsJsonAsync($"/api/signatures/sign-attachment/{attachmentId}", req, JsonOptions, ct);
        await EnsureSuccessAsync(resp, ct);
        return (await resp.Content.ReadFromJsonAsync<SignDocumentResponseDto>(JsonOptions, ct))!;
    }

    public Task<IReadOnlyList<DigitalSignatureItemDto>> GetCorrespondenceSignaturesAsync(Guid correspondenceId, CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<DigitalSignatureItemDto>>($"/api/signatures/correspondences/{correspondenceId}", ct);

    public async Task ReissueRevokeSignaturesAsync(Guid correspondenceId, string reasonAr, CancellationToken ct = default)
    {
        using var resp = await _http.PostAsJsonAsync($"/api/signatures/correspondences/{correspondenceId}/reissue-revoke", new ReissueRevokeRequestDto(reasonAr), JsonOptions, ct);
        await EnsureSuccessAsync(resp, ct);
    }

    public async Task<byte[]> DownloadSignedPdfAsync(Guid signatureId, CancellationToken ct = default)
    {
        using var resp = await _http.GetAsync($"/api/signatures/{signatureId}/download", ct);
        await EnsureSuccessAsync(resp, ct);
        return await resp.Content.ReadAsByteArrayAsync(ct);
    }

    public async Task<AttachmentDownloadResult> DownloadStampedSignedPdfAsync(Guid signatureId, string mode, CancellationToken ct = default)
    {
        var url = $"/api/signatures/{signatureId}/download?mode={Uri.EscapeDataString(mode)}";
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.TryAddWithoutValidation("X-Tarasol-Client-Host", Environment.MachineName);
        using var resp = await _http.SendAsync(req, ct);
        await EnsureSuccessAsync(resp, ct);
        var bytes = await resp.Content.ReadAsByteArrayAsync(ct);
        var contentType = resp.Content.Headers.ContentType?.MediaType ?? "application/pdf";
        var fileName = ExtractFileName(resp, $"signed-{signatureId:N}.pdf");
        var origSha = resp.Headers.TryGetValues("X-Tarasol-Original-Sha256", out var vOrig) ? vOrig.FirstOrDefault() : null;
        var delivSha = resp.Headers.TryGetValues("X-Tarasol-Delivered-Sha256", out var vDeliv) ? vDeliv.FirstOrDefault() : null;
        var traceEvent = resp.Headers.TryGetValues("X-Tarasol-Trace-Event", out var vEvt) ? vEvt.FirstOrDefault() : null;
        var forensicCode = resp.Headers.TryGetValues("X-Tarasol-Forensic-Code", out var vCode) ? vCode.FirstOrDefault() : null;
        return new AttachmentDownloadResult(bytes, contentType, fileName, origSha, delivSha, traceEvent, forensicCode);
    }

    public async Task<VerifySignatureResponseDto> VerifySignedDocumentAsync(string? pdfFilePath, string? qrPayload = null, CancellationToken ct = default)
    {
        using var form = new MultipartFormDataContent();
        if (!string.IsNullOrWhiteSpace(pdfFilePath) && File.Exists(pdfFilePath))
        {
            var bytes = await File.ReadAllBytesAsync(pdfFilePath, ct);
            var fc = new ByteArrayContent(bytes);
            fc.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/pdf");
            form.Add(fc, "file", Path.GetFileName(pdfFilePath));
        }
        if (!string.IsNullOrWhiteSpace(qrPayload))
        {
            form.Add(new StringContent(qrPayload), "qrPayload");
        }
        using var resp = await _http.PostAsync("/api/signatures/verify-document", form, ct);
        await EnsureSuccessAsync(resp, ct);
        return (await resp.Content.ReadFromJsonAsync<VerifySignatureResponseDto>(JsonOptions, ct))!;
    }

    private async Task<T> GetAsync<T>(string relativeUrl, CancellationToken ct)
    {
        using var resp = await _http.GetAsync(relativeUrl, ct);
        await EnsureSuccessAsync(resp, ct);
        return (await resp.Content.ReadFromJsonAsync<T>(JsonOptions, ct))!;
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage resp, CancellationToken ct)
    {
        if (resp.IsSuccessStatusCode)
        {
            return;
        }

        var raw = await resp.Content.ReadAsStringAsync(ct);
        ProblemDetailsDto? problem = null;
        try
        {
            if (!string.IsNullOrWhiteSpace(raw) && raw.TrimStart().StartsWith('{'))
            {
                problem = JsonSerializer.Deserialize<ProblemDetailsDto>(raw, JsonOptions);
            }
        }
        catch
        {
            // Non-JSON body
        }

        string? errorCode = null;
        int? retryAfter = null;
        if (problem?.Extensions is not null)
        {
            if (problem.Extensions.TryGetValue("errorCode", out var codeObj) ||
                problem.Extensions.TryGetValue("code", out codeObj))
            {
                errorCode = codeObj?.ToString();
            }
            if (problem.Extensions.TryGetValue("retryAfterSeconds", out var retryObj) &&
                int.TryParse(retryObj?.ToString(), out var seconds))
            {
                retryAfter = seconds;
            }
        }

        if (!retryAfter.HasValue && resp.Headers.RetryAfter?.Delta is TimeSpan delta)
        {
            retryAfter = (int)Math.Ceiling(delta.TotalSeconds);
        }

        var message = problem?.Detail ?? problem?.Title ?? resp.StatusCode switch
        {
            HttpStatusCode.Unauthorized => "غير مصرح بالوصول — يرجى التحقق من بيانات تسجيل الدخول.",
            HttpStatusCode.Forbidden => "لا تملك الصلاحية اللازمة لتنفيذ هذا الإجراء.",
            HttpStatusCode.Locked => "الحساب مقفل مؤقتاً بسبب محاولات دخول متكررة.",
            HttpStatusCode.NotFound => "السجل المطلوب غير موجود أو غير متاح ضمن نطاقك.",
            _ => $"تعذر إتمام الطلب ({(int)resp.StatusCode})."
        };

        throw new TarasolApiException(resp.StatusCode, message, errorCode, retryAfter);
    }

    public async Task<ClientUpdatePolicyDto?> GetClientUpdatePolicyAsync(CancellationToken ct = default)
    {
        try
        {
            using var resp = await _http.GetAsync("/api/client/update-policy", ct);
            if (!resp.IsSuccessStatusCode) return null;
            return await resp.Content.ReadFromJsonAsync<ClientUpdatePolicyDto>(JsonOptions, ct);
        }
        catch
        {
            return null;
        }
    }

    private static string ExtractFileName(HttpResponseMessage resp, string fallback)
    {
        var cd = resp.Content.Headers.ContentDisposition;
        var raw = cd?.FileNameStar ?? cd?.FileName;
        return string.IsNullOrWhiteSpace(raw) ? fallback : raw.Trim('"');
    }

    private static string GuessMimeType(string path) =>
        Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".pdf" => "application/pdf",
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".tif" or ".tiff" => "image/tiff",
            _ => "application/octet-stream"
        };
}
