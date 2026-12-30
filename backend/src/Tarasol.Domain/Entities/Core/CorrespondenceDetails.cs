using Tarasol.Domain.Common;
using Tarasol.Domain.Entities.Iam;
using Tarasol.Domain.Enums;

namespace Tarasol.Domain.Entities.Core;

public class CorrespondenceRouting : AuditableEntity
{
    protected CorrespondenceRouting() { }

    public CorrespondenceRouting(
        Guid correspondenceId,
        int sequenceOrder,
        Guid fromUserId,
        Guid fromDepartmentId,
        Guid toDepartmentId,
        Guid? toSectionId,
        Guid? toEmployeeId,
        bool isPrimary,
        RoutingActionType actionType,
        string instructionText,
        DateTime sentAtUtc,
        string sentHijriDate,
        DateTime? stepDueDateUtc,
        string? deliveryManifestNumber = null,
        RoutingMode routingMode = RoutingMode.ExclusiveTransfer,
        Guid? parentRoutingId = null,
        Guid? batchGroupId = null,
        Guid? actedOnBehalfOfUserId = null)
    {
        CorrespondenceId = correspondenceId;
        SequenceOrder = sequenceOrder;
        FromUserId = fromUserId;
        FromDepartmentId = fromDepartmentId;
        ToDepartmentId = toDepartmentId;
        ToSectionId = toSectionId;
        ToEmployeeId = toEmployeeId;
        IsPrimary = isPrimary;
        ActionType = actionType;
        RoutingMode = routingMode;
        ParentRoutingId = parentRoutingId;
        BatchGroupId = batchGroupId;
        ActedOnBehalfOfUserId = actedOnBehalfOfUserId;
        InstructionText = instructionText.Trim();
        InstructionNormalized = ArabicTextNormalizer.Normalize(InstructionText);
        Status = RoutingStatus.PendingReceipt;
        SentAtUtc = sentAtUtc;
        SentHijriDate = sentHijriDate;
        StepDueDateUtc = stepDueDateUtc;
        DeliveryManifestNumber = deliveryManifestNumber?.Trim();
        MarkCreated(sentAtUtc, fromUserId);
    }

    public Guid CorrespondenceId { get; private set; }
    public int SequenceOrder { get; private set; }
    public Guid FromUserId { get; private set; }
    public Guid FromDepartmentId { get; private set; }
    public Guid ToDepartmentId { get; private set; }
    public Guid? ToSectionId { get; private set; }
    public Guid? ToEmployeeId { get; private set; }
    public bool IsPrimary { get; private set; }
    public RoutingActionType ActionType { get; private set; }
    public RoutingMode RoutingMode { get; private set; } = RoutingMode.ExclusiveTransfer;
    public Guid? ParentRoutingId { get; private set; }
    public Guid? BatchGroupId { get; private set; }
    public string InstructionText { get; private set; } = string.Empty;
    public string InstructionNormalized { get; private set; } = string.Empty;
    public RoutingStatus Status { get; private set; }
    public DateTime SentAtUtc { get; private set; }
    public string SentHijriDate { get; private set; } = string.Empty;
    public DateTime? ReceivedAtUtc { get; private set; }
    public Guid? ReceivedByUserId { get; private set; }
    public Guid? ActedOnBehalfOfUserId { get; private set; }
    public Guid? ReceivedOnBehalfOfUserId { get; private set; }
    public DateTime? RepliedAtUtc { get; private set; }
    public Guid? RepliedByUserId { get; private set; }
    public Guid? RepliedOnBehalfOfUserId { get; private set; }
    public string? ReplyText { get; private set; }
    public string? ReturnReason { get; private set; }
    public DateTime? ArchivedCopyAtUtc { get; private set; }
    public Guid? ArchivedCopyByUserId { get; private set; }
    public Guid? ArchivedCopyOnBehalfOfUserId { get; private set; }
    public DateTime? CompletedAtUtc { get; private set; }
    public DateTime? StepDueDateUtc { get; private set; }
    public string? DeliveryManifestNumber { get; private set; }
    public byte EscalationLevel { get; private set; }

    public Correspondence Correspondence { get; private set; } = null!;
    public Department ToDepartment { get; private set; } = null!;
    public Section? ToSection { get; private set; }
    public Employee? ToEmployee { get; private set; }

    public void MarkReceived(DateTime utcNow, Guid actorUserId, Guid? onBehalfOfUserId = null)
    {
        if (Status is RoutingStatus.Completed or RoutingStatus.Returned or RoutingStatus.ArchivedCopy)
        {
            throw new Exceptions.DomainRuleException("BR-ROUTE-ALREADY-COMPLETED", "لا يمكن تأكيد استلام إحالة تم إنهاؤها مسبقاً.");
        }
        if (!ReceivedAtUtc.HasValue)
        {
            ReceivedAtUtc = utcNow;
            ReceivedByUserId = actorUserId;
            ReceivedOnBehalfOfUserId = onBehalfOfUserId;
        }
        if (Status == RoutingStatus.PendingReceipt)
        {
            Status = RoutingStatus.Received;
        }
        MarkUpdated(utcNow, actorUserId);
    }

    public void Complete(DateTime utcNow, Guid actorUserId)
    {
        if (Status is RoutingStatus.Completed or RoutingStatus.Returned or RoutingStatus.ArchivedCopy)
        {
            throw new Exceptions.DomainRuleException("BR-ROUTE-ALREADY-COMPLETED", "تم إنجاز هذه الإحالة مسبقاً ولا يمكن تكرار الإنجاز.");
        }
        Status = RoutingStatus.Completed;
        CompletedAtUtc = utcNow;
        MarkUpdated(utcNow, actorUserId);
    }

    public void RecordReply(string replyText, DateTime utcNow, Guid actorUserId, Guid? onBehalfOfUserId = null)
    {
        if (string.IsNullOrWhiteSpace(replyText))
        {
            throw new Exceptions.DomainRuleException("BR-REPLY-EMPTY", "يجب كتابة نص الرد قبل الإرسال.");
        }
        if (Status is RoutingStatus.Completed or RoutingStatus.Returned or RoutingStatus.ArchivedCopy)
        {
            throw new Exceptions.DomainRuleException("BR-ROUTE-ALREADY-COMPLETED", "تم الرد على هذه الإحالة أو إنهاؤها مسبقاً.");
        }
        if (!ReceivedAtUtc.HasValue)
        {
            ReceivedAtUtc = utcNow;
            ReceivedByUserId = actorUserId;
            ReceivedOnBehalfOfUserId = onBehalfOfUserId;
        }
        ReplyText = replyText.Trim();
        RepliedAtUtc = utcNow;
        RepliedByUserId = actorUserId;
        RepliedOnBehalfOfUserId = onBehalfOfUserId;
        Status = RoutingStatus.Completed;
        CompletedAtUtc = utcNow;
        MarkUpdated(utcNow, actorUserId);
    }

    public void MarkReturned(string reasonAr, DateTime utcNow, Guid actorUserId, Guid? onBehalfOfUserId = null)
    {
        if (string.IsNullOrWhiteSpace(reasonAr))
        {
            throw new Exceptions.DomainRuleException("BR-RETURN-REASON", "يجب ذكر سبب إرجاع المعاملة.");
        }
        if (Status is RoutingStatus.Completed or RoutingStatus.Returned or RoutingStatus.ArchivedCopy)
        {
            throw new Exceptions.DomainRuleException("BR-ROUTE-ALREADY-COMPLETED", "تم إنهاء أو إرجاع هذه الإحالة مسبقاً.");
        }
        ReturnReason = reasonAr.Trim();
        Status = RoutingStatus.Returned;
        CompletedAtUtc = utcNow;
        if (!ReceivedAtUtc.HasValue)
        {
            ReceivedAtUtc = utcNow;
            ReceivedByUserId = actorUserId;
            ReceivedOnBehalfOfUserId = onBehalfOfUserId;
        }
        MarkUpdated(utcNow, actorUserId);
    }

    public void MarkCopyArchived(DateTime utcNow, Guid actorUserId, Guid? onBehalfOfUserId = null)
    {
        if (RoutingMode != RoutingMode.SharedForInfo)
        {
            throw new Exceptions.DomainRuleException("BR-ARCHIVE-COPY-MODE", "أرشفة النسخة الفرعية متاحة فقط لإحالات الاطلاع المشتركة.");
        }
        if (Status == RoutingStatus.ArchivedCopy)
        {
            throw new Exceptions.DomainRuleException("BR-COPY-ALREADY-ARCHIVED", "تمت أرشفة هذه النسخة مسبقاً.");
        }
        if (!ReceivedAtUtc.HasValue)
        {
            ReceivedAtUtc = utcNow;
            ReceivedByUserId = actorUserId;
            ReceivedOnBehalfOfUserId = onBehalfOfUserId;
        }
        ArchivedCopyAtUtc = utcNow;
        ArchivedCopyByUserId = actorUserId;
        ArchivedCopyOnBehalfOfUserId = onBehalfOfUserId;
        Status = RoutingStatus.ArchivedCopy;
        CompletedAtUtc = utcNow;
        MarkUpdated(utcNow, actorUserId);
    }

    public void Escalate(byte level, DateTime utcNow)
    {
        EscalationLevel = level;
        Status = RoutingStatus.Escalated;
        MarkUpdated(utcNow, null);
    }
}

public class CorrespondenceNote : AuditableEntity
{
    protected CorrespondenceNote() { }

    public CorrespondenceNote(
        Guid correspondenceId,
        Guid authorUserId,
        Guid authorDepartmentId,
        string noteText,
        bool isConfidential,
        bool isOfficialDecision,
        DateTime utcNow,
        Guid? targetUserId = null,
        Guid? relatedRoutingId = null,
        bool isManagerNotification = false)
    {
        CorrespondenceId = correspondenceId;
        AuthorUserId = authorUserId;
        AuthorDepartmentId = authorDepartmentId;
        NoteText = noteText.Trim();
        NoteNormalized = ArabicTextNormalizer.Normalize(NoteText);
        IsConfidential = isConfidential;
        IsOfficialDecision = isOfficialDecision;
        TargetUserId = targetUserId;
        RelatedRoutingId = relatedRoutingId;
        IsManagerNotification = isManagerNotification;
        MarkCreated(utcNow, authorUserId);
    }

    public Guid CorrespondenceId { get; private set; }
    public Guid AuthorUserId { get; private set; }
    public Guid AuthorDepartmentId { get; private set; }
    public string NoteText { get; private set; } = string.Empty;
    public string NoteNormalized { get; private set; } = string.Empty;
    public bool IsConfidential { get; private set; }
    public bool IsOfficialDecision { get; private set; }
    public Guid? TargetUserId { get; private set; }
    public Guid? RelatedRoutingId { get; private set; }
    public bool IsManagerNotification { get; private set; }

    public Correspondence Correspondence { get; private set; } = null!;
}

public class CorrespondenceLink : AuditableEntity
{
    protected CorrespondenceLink() { }

    public CorrespondenceLink(Guid sourceCorrespondenceId, Guid targetCorrespondenceId, string linkTypeAr, string? notes, DateTime utcNow, Guid actorUserId)
    {
        SourceCorrespondenceId = sourceCorrespondenceId;
        TargetCorrespondenceId = targetCorrespondenceId;
        LinkTypeAr = linkTypeAr.Trim();
        Notes = notes?.Trim();
        MarkCreated(utcNow, actorUserId);
    }

    public Guid SourceCorrespondenceId { get; private set; }
    public Guid TargetCorrespondenceId { get; private set; }
    public string LinkTypeAr { get; private set; } = string.Empty;
    public string? Notes { get; private set; }

    public Correspondence SourceCorrespondence { get; private set; } = null!;
    public Correspondence TargetCorrespondence { get; private set; } = null!;
}

public class CorrespondenceReadReceipt : AppendOnlyEntity
{
    protected CorrespondenceReadReceipt() { }

    public CorrespondenceReadReceipt(Guid correspondenceId, Guid userId, DateTime readAtUtc)
    {
        CorrespondenceId = correspondenceId;
        UserId = userId;
        ReadAtUtc = readAtUtc;
    }

    public Guid CorrespondenceId { get; private set; }
    public Guid UserId { get; private set; }
    public DateTime ReadAtUtc { get; private set; }

    public Correspondence Correspondence { get; private set; } = null!;
}

public class CorrespondenceHistoryEntry : AppendOnlyEntity
{
    protected CorrespondenceHistoryEntry() { }

    public CorrespondenceHistoryEntry(
        Guid correspondenceId,
        DateTime occurredAtUtc,
        string occurredHijriDate,
        Guid actorUserId,
        string actorNameAr,
        string eventType,
        string descriptionAr)
    {
        CorrespondenceId = correspondenceId;
        OccurredAtUtc = occurredAtUtc;
        OccurredHijriDate = occurredHijriDate;
        ActorUserId = actorUserId;
        ActorNameAr = actorNameAr.Trim();
        EventType = eventType.Trim();
        DescriptionAr = descriptionAr.Trim();
    }

    public Guid CorrespondenceId { get; private set; }
    public DateTime OccurredAtUtc { get; private set; }
    public string OccurredHijriDate { get; private set; } = string.Empty;
    public Guid ActorUserId { get; private set; }
    public string ActorNameAr { get; private set; } = string.Empty;
    public string EventType { get; private set; } = string.Empty;
    public string DescriptionAr { get; private set; } = string.Empty;

    public Correspondence Correspondence { get; private set; } = null!;
}

public class CorrespondenceRecipient : AuditableEntity
{
    protected CorrespondenceRecipient() { }

    public CorrespondenceRecipient(
        Guid correspondenceId,
        Guid externalEntityId,
        RecipientRole recipientRole,
        DateTime utcNow,
        Guid actorUserId)
    {
        CorrespondenceId = correspondenceId;
        ExternalEntityId = externalEntityId;
        RecipientRole = recipientRole;
        MarkCreated(utcNow, actorUserId);
    }

    public Guid CorrespondenceId { get; private set; }
    public Guid ExternalEntityId { get; private set; }
    public RecipientRole RecipientRole { get; private set; }
    public bool IsDelivered { get; private set; }
    public DateTime? DeliveredAtUtc { get; private set; }
    public string? DeliveryRecipientName { get; private set; }
    public string? DeliveryReceiptCode { get; private set; }

    public Correspondence Correspondence { get; private set; } = null!;
    public ExternalEntity ExternalEntity { get; private set; } = null!;

    public void MarkDelivered(string? recipientName, string? receiptCode, DateTime utcNow, Guid actorUserId)
    {
        IsDelivered = true;
        DeliveredAtUtc = utcNow;
        DeliveryRecipientName = recipientName?.Trim();
        DeliveryReceiptCode = receiptCode?.Trim();
        MarkUpdated(utcNow, actorUserId);
    }
}
