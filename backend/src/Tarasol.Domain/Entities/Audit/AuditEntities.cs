using Tarasol.Domain.Common;

namespace Tarasol.Domain.Entities.Audit;

public class AuditLog : AppendOnlyEntity
{
    protected AuditLog() { }

    public AuditLog(
        DateTime occurredAtUtc,
        Guid? userId,
        string? username,
        Guid? sessionId,
        string? ipAddress,
        string actionType,
        string entityName,
        string? entityId,
        string? oldValuesJson,
        string? newValuesJson,
        string? correlationId = null,
        string? summaryAr = null)
    {
        OccurredAtUtc = occurredAtUtc;
        UserId = userId;
        Username = username;
        SessionId = sessionId;
        IpAddress = ipAddress;
        ActionType = actionType;
        EntityName = entityName;
        EntityId = entityId;
        OldValuesJson = oldValuesJson;
        NewValuesJson = newValuesJson;
        CorrelationId = correlationId;
        SummaryAr = summaryAr;
    }

    public DateTime OccurredAtUtc { get; private set; }
    public Guid? UserId { get; private set; }
    public string? Username { get; private set; }
    public Guid? SessionId { get; private set; }
    public string? IpAddress { get; private set; }
    public string ActionType { get; private set; } = string.Empty;
    public string EntityName { get; private set; } = string.Empty;
    public string? EntityId { get; private set; }
    public string? OldValuesJson { get; private set; }
    public string? NewValuesJson { get; private set; }
    public string? CorrelationId { get; private set; }
    public string? SummaryAr { get; private set; }
}

public class LoginLog : AppendOnlyEntity
{
    protected LoginLog() { }

    public LoginLog(
        DateTime occurredAtUtc,
        string usernameAttempted,
        Guid? userId,
        string clientApp,
        string ipAddress,
        string? deviceName,
        bool succeeded,
        string? failureReason = null,
        Guid? sessionId = null)
    {
        OccurredAtUtc = occurredAtUtc;
        UsernameAttempted = usernameAttempted;
        UserId = userId;
        ClientApp = clientApp;
        IpAddress = ipAddress;
        DeviceName = deviceName;
        Succeeded = succeeded;
        FailureReason = failureReason;
        SessionId = sessionId;
    }

    public DateTime OccurredAtUtc { get; private set; }
    public string UsernameAttempted { get; private set; } = string.Empty;
    public Guid? UserId { get; private set; }
    public string ClientApp { get; private set; } = string.Empty;
    public string IpAddress { get; private set; } = string.Empty;
    public string? DeviceName { get; private set; }
    public bool Succeeded { get; private set; }
    public string? FailureReason { get; private set; }
    public Guid? SessionId { get; private set; }
}

public class AttachmentAccessLog : AppendOnlyEntity
{
    protected AttachmentAccessLog() { }

    public AttachmentAccessLog(
        DateTime occurredAtUtc,
        Guid userId,
        string username,
        string forensicTraceCode,
        Guid attachmentId,
        Guid correspondenceId,
        string actionType,
        string traceEventCode,
        string deliveredSha256,
        string originalSha256,
        string? machineName = null,
        string? ipAddress = null)
    {
        OccurredAtUtc = occurredAtUtc;
        UserId = userId;
        Username = username;
        ForensicTraceCode = forensicTraceCode;
        AttachmentId = attachmentId;
        CorrespondenceId = correspondenceId;
        ActionType = actionType;
        TraceEventCode = traceEventCode;
        DeliveredSha256 = deliveredSha256;
        OriginalSha256 = originalSha256;
        MachineName = machineName;
        IpAddress = ipAddress;
    }

    public DateTime OccurredAtUtc { get; private set; }
    public Guid UserId { get; private set; }
    public string Username { get; private set; } = string.Empty;
    public string ForensicTraceCode { get; private set; } = string.Empty;
    public Guid AttachmentId { get; private set; }
    public Guid CorrespondenceId { get; private set; }
    public string ActionType { get; private set; } = string.Empty;
    public string TraceEventCode { get; private set; } = string.Empty;
    public string DeliveredSha256 { get; private set; } = string.Empty;
    public string OriginalSha256 { get; private set; } = string.Empty;
    public string? MachineName { get; private set; }
    public string? IpAddress { get; private set; }
}
