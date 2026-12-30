using Tarasol.Domain.Common;

namespace Tarasol.Domain.Entities.Ops;

public class NotificationItem : AppendOnlyEntity
{
    protected NotificationItem() { }

    public NotificationItem(
        Guid recipientUserId,
        Guid? correspondenceId,
        string category,
        string titleAr,
        string messageAr,
        string severity,
        DateTime createdAtUtc)
    {
        RecipientUserId = recipientUserId;
        CorrespondenceId = correspondenceId;
        Category = category;
        TitleAr = titleAr.Trim();
        MessageAr = messageAr.Trim();
        Severity = severity;
        CreatedAtUtc = createdAtUtc;
    }

    public Guid RecipientUserId { get; private set; }
    public Guid? CorrespondenceId { get; private set; }
    public string Category { get; private set; } = string.Empty;
    public string TitleAr { get; private set; } = string.Empty;
    public string MessageAr { get; private set; } = string.Empty;
    public string Severity { get; private set; } = "Info";
    public bool IsRead { get; private set; }
    public DateTime? ReadAtUtc { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    public void MarkRead(DateTime utcNow)
    {
        if (!IsRead)
        {
            IsRead = true;
            ReadAtUtc = utcNow;
        }
    }
}

public class OutboxMessage : AppendOnlyEntity
{
    protected OutboxMessage() { }

    public OutboxMessage(DateTime occurredAtUtc, string eventType, string payloadJson)
    {
        OccurredAtUtc = occurredAtUtc;
        EventType = eventType;
        PayloadJson = payloadJson;
    }

    public DateTime OccurredAtUtc { get; private set; }
    public string EventType { get; private set; } = string.Empty;
    public string PayloadJson { get; private set; } = string.Empty;
    public DateTime? ProcessedAtUtc { get; private set; }
    public int RetryCount { get; private set; }
    public string? LastError { get; private set; }

    public void MarkProcessed(DateTime utcNow) => ProcessedAtUtc = utcNow;

    public void RecordFailure(string error)
    {
        RetryCount++;
        LastError = error.Length > 2000 ? error[..2000] : error;
    }
}

public class BackupJobLog : AppendOnlyEntity
{
    protected BackupJobLog() { }

    public BackupJobLog(DateTime startedAtUtc, string backupType, string destinationPath, Guid? triggeredByUserId)
    {
        StartedAtUtc = startedAtUtc;
        BackupType = backupType;
        DestinationPath = destinationPath;
        Status = "Running";
        TriggeredByUserId = triggeredByUserId;
    }

    public DateTime StartedAtUtc { get; private set; }
    public DateTime? CompletedAtUtc { get; private set; }
    public string BackupType { get; private set; } = string.Empty;
    public string DestinationPath { get; private set; } = string.Empty;
    public long? FileSizeBytes { get; private set; }
    public string? Sha256Hash { get; private set; }
    public bool VerifyOnlySucceeded { get; private set; }
    public string Status { get; private set; } = "Running";
    public string? ErrorMessage { get; private set; }
    public Guid? TriggeredByUserId { get; private set; }

    public void CompleteSuccess(DateTime utcNow, long fileSizeBytes, string sha256Hash, bool verifyOnlySucceeded)
    {
        CompletedAtUtc = utcNow;
        FileSizeBytes = fileSizeBytes;
        Sha256Hash = sha256Hash;
        VerifyOnlySucceeded = verifyOnlySucceeded;
        Status = "Succeeded";
    }

    public void CompleteFailure(DateTime utcNow, string errorMessage)
    {
        CompletedAtUtc = utcNow;
        Status = "Failed";
        ErrorMessage = errorMessage.Length > 2000 ? errorMessage[..2000] : errorMessage;
    }
}

public class ScheduledJobRun : AppendOnlyEntity
{
    protected ScheduledJobRun() { }

    public ScheduledJobRun(string jobName, DateTime startedAtUtc)
    {
        JobName = jobName;
        StartedAtUtc = startedAtUtc;
        Status = "Running";
    }

    public string JobName { get; private set; } = string.Empty;
    public DateTime StartedAtUtc { get; private set; }
    public DateTime? FinishedAtUtc { get; private set; }
    public string Status { get; private set; } = "Running";
    public int ItemsProcessed { get; private set; }
    public string? SummaryMessage { get; private set; }

    public void Complete(DateTime utcNow, string status, int itemsProcessed, string? summaryMessage)
    {
        FinishedAtUtc = utcNow;
        Status = status;
        ItemsProcessed = itemsProcessed;
        SummaryMessage = summaryMessage;
    }
}
