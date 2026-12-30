using Tarasol.Domain.Common;
using Tarasol.Domain.Entities.Dms;
using Tarasol.Domain.Entities.Iam;
using Tarasol.Domain.Enums;
using Tarasol.Domain.Exceptions;
using Tarasol.Domain.Services;

namespace Tarasol.Domain.Entities.Core;

public class Correspondence : AuditableEntity
{
    private readonly List<CorrespondenceRouting> _routings = [];
    private readonly List<CorrespondenceNote> _notes = [];
    private readonly List<Attachment> _attachments = [];
    private readonly List<CorrespondenceReadReceipt> _readReceipts = [];
    private readonly List<CorrespondenceHistoryEntry> _historyEntries = [];
    private readonly List<CorrespondenceRecipient> _recipients = [];

    protected Correspondence() { }

    public Correspondence(
        string registryNumber,
        int sequenceNumber,
        short hijriYear,
        CorrespondenceDirection direction,
        string classificationAr,
        string sourceTypeAr,
        string subject,
        string? summaryAr,
        string? searchTags,
        Guid? externalEntityId,
        string? externalReferenceNumber,
        DateOnly? externalDocumentDate,
        DateTime registeredAtUtc,
        string registeredHijriDate,
        PriorityLevel priority,
        SecrecyLevel secrecyLevel,
        Guid ownerDepartmentId,
        Guid? ownerSectionId,
        Guid? assignedEmployeeId,
        Guid registeredByUserId,
        DateTime? dueDateUtc,
        string? dueDateHijri,
        bool needsReply)
    {
        RegistryNumber = registryNumber.Trim().ToUpperInvariant();
        SequenceNumber = sequenceNumber;
        HijriYear = hijriYear;
        Direction = direction;
        ClassificationAr = classificationAr.Trim();
        SourceTypeAr = sourceTypeAr.Trim();
        Subject = subject.Trim();
        SubjectNormalized = ArabicTextNormalizer.Normalize(Subject);
        SummaryAr = summaryAr?.Trim();
        SearchTags = searchTags?.Trim();
        SearchTagsNormalized = string.IsNullOrWhiteSpace(SearchTags) ? null : ArabicTextNormalizer.Normalize(SearchTags);
        ExternalEntityId = externalEntityId;
        ExternalReferenceNumber = externalReferenceNumber?.Trim();
        ExternalDocumentDate = externalDocumentDate;
        RegisteredAtUtc = registeredAtUtc;
        RegisteredHijriDate = registeredHijriDate;
        Status = CorrespondenceStatus.Registered;
        Priority = priority;
        SecrecyLevel = secrecyLevel;
        OwnerDepartmentId = ownerDepartmentId;
        OwnerSectionId = ownerSectionId;
        AssignedEmployeeId = assignedEmployeeId;
        RegisteredByUserId = registeredByUserId;
        CurrentHolderDepartmentId = ownerDepartmentId;
        CurrentHolderSectionId = ownerSectionId;
        CurrentHolderEmployeeId = assignedEmployeeId;
        CurrentHolderUserId = registeredByUserId;
        CurrentHolderSinceUtc = registeredAtUtc;
        DueDateUtc = dueDateUtc;
        DueDateHijri = dueDateHijri;
        NeedsReply = needsReply;
        ReplyStatusAr = needsReply ? "بانتظار الرد" : null;
        MarkCreated(registeredAtUtc, registeredByUserId);
    }

    public string RegistryNumber { get; private set; } = string.Empty;
    public int SequenceNumber { get; private set; }
    public short HijriYear { get; private set; }
    public CorrespondenceDirection Direction { get; private set; }
    public string ClassificationAr { get; private set; } = string.Empty;
    public string SourceTypeAr { get; private set; } = string.Empty;
    public string Subject { get; private set; } = string.Empty;
    public string SubjectNormalized { get; private set; } = string.Empty;
    public string? SummaryAr { get; private set; }
    public string? SearchTags { get; private set; }
    public string? SearchTagsNormalized { get; private set; }
    public Guid? ExternalEntityId { get; private set; }
    public string? ExternalReferenceNumber { get; private set; }
    public DateOnly? ExternalDocumentDate { get; private set; }
    public DateTime RegisteredAtUtc { get; private set; }
    public string RegisteredHijriDate { get; private set; } = string.Empty;
    public CorrespondenceStatus Status { get; private set; }
    public PriorityLevel Priority { get; private set; }
    public SecrecyLevel SecrecyLevel { get; private set; }
    public Guid OwnerDepartmentId { get; private set; }
    public Guid? OwnerSectionId { get; private set; }
    public Guid? AssignedEmployeeId { get; private set; }
    public Guid RegisteredByUserId { get; private set; }
    public DateTime? DueDateUtc { get; private set; }
    public string? DueDateHijri { get; private set; }
    public string? DueDateLastChangeReason { get; private set; }
    public int DueDateChangeCount { get; private set; }
    public bool IsRoutingLocked { get; private set; }
    public string? LockReason { get; private set; }
    public Guid? LockedByUserId { get; private set; }
    public DateTime? LockedAtUtc { get; private set; }
    public bool NeedsReply { get; private set; }
    public string? ReplyStatusAr { get; private set; }
    public bool IsDelivered { get; private set; }
    public DateTime? DeliveredAtUtc { get; private set; }
    public bool IsSettled { get; private set; }
    public DateTime? SettledAtUtc { get; private set; }
    public Guid? SettledByUserId { get; private set; }
    public string? SettlementNote { get; private set; }
    public Guid? RelatedCorrespondenceId { get; private set; }
    public string? SignedQrPayload { get; private set; }

    // Single-holder workflow state (server-enforced custody)
    public Guid? CurrentHolderDepartmentId { get; private set; }
    public Guid? CurrentHolderSectionId { get; private set; }
    public Guid? CurrentHolderEmployeeId { get; private set; }
    public Guid? CurrentHolderUserId { get; private set; }
    public DateTime? CurrentHolderSinceUtc { get; private set; }
    public Guid? CurrentHolderRoutingId { get; private set; }
    public Guid? WaitingBatchGroupId { get; private set; }
    public RoutingMode? WaitingMode { get; private set; }
    public Guid? WaitingReturnToDepartmentId { get; private set; }
    public Guid? WaitingReturnToSectionId { get; private set; }
    public Guid? WaitingReturnToEmployeeId { get; private set; }
    public Guid? WaitingReturnToUserId { get; private set; }
    public Guid? WaitingReturnToRoutingId { get; private set; }
    public DateTime? ElectronicallyArchivedAtUtc { get; private set; }
    public Guid? ElectronicallyArchivedByUserId { get; private set; }

    public ExternalEntity? ExternalEntity { get; private set; }
    public Department OwnerDepartment { get; private set; } = null!;
    public Section? OwnerSection { get; private set; }
    public Employee? AssignedEmployee { get; private set; }
    public Correspondence? RelatedCorrespondence { get; private set; }
    public CorrespondenceArchiveRecord? ArchiveRecord { get; private set; }
    public IReadOnlyCollection<CorrespondenceRouting> Routings => _routings;
    public IReadOnlyCollection<CorrespondenceNote> Notes => _notes;
    public IReadOnlyCollection<Attachment> Attachments => _attachments;
    public IReadOnlyCollection<CorrespondenceReadReceipt> ReadReceipts => _readReceipts;
    public IReadOnlyCollection<CorrespondenceHistoryEntry> HistoryEntries => _historyEntries;
    public IReadOnlyCollection<CorrespondenceRecipient> Recipients => _recipients;

    public void TransitionStatus(CorrespondenceStatus nextStatus, DateTime utcNow, Guid actorUserId)
    {
        if (Status == nextStatus)
        {
            return;
        }

        CorrespondenceStateMachine.EnsureTransitionAllowed(Status, nextStatus);
        Status = nextStatus;
        MarkUpdated(utcNow, actorUserId);
    }

    public void LockRouting(string reasonAr, DateTime utcNow, Guid actorUserId)
    {
        if (string.IsNullOrWhiteSpace(reasonAr))
        {
            throw new DomainRuleException("BR-LOCK-REASON", "يجب تحديد سبب قفل الإحالة.");
        }

        if (Status is CorrespondenceStatus.Archived or CorrespondenceStatus.Closed)
        {
            throw new DomainRuleException("BR-STATE-LOCKED", "المعاملة مؤرشفة أو مغلقة ولا تحتاج قفل إحالة.");
        }

        IsRoutingLocked = true;
        LockReason = reasonAr.Trim();
        LockedByUserId = actorUserId;
        LockedAtUtc = utcNow;
        MarkUpdated(utcNow, actorUserId);
    }

    public void UnlockRouting(DateTime utcNow, Guid actorUserId)
    {
        IsRoutingLocked = false;
        LockReason = null;
        LockedByUserId = null;
        LockedAtUtc = null;
        MarkUpdated(utcNow, actorUserId);
    }

    public void ExtendOrModifyDueDate(DateTime newDueDateUtc, string? newDueDateHijri, string changeReasonAr, DateTime utcNow, Guid actorUserId)
    {
        if (string.IsNullOrWhiteSpace(changeReasonAr) || changeReasonAr.Trim().Length < 5)
        {
            throw new DomainRuleException("BR-10", "تعديل تاريخ الاستحقاق يتطلب ذكر سبب واضح وموثق لا يقل عن 5 أحرف.");
        }

        DueDateUtc = newDueDateUtc;
        DueDateHijri = newDueDateHijri;
        DueDateLastChangeReason = changeReasonAr.Trim();
        DueDateChangeCount++;
        MarkUpdated(utcNow, actorUserId);
    }

    public void MarkDelivered(DateTime utcNow, Guid actorUserId)
    {
        if (IsDelivered) return;
        IsDelivered = true;
        DeliveredAtUtc = utcNow;
        if (Status is not CorrespondenceStatus.Settled and not CorrespondenceStatus.Archived and not CorrespondenceStatus.Closed)
        {
            Status = CorrespondenceStatus.Delivered;
        }
        MarkUpdated(utcNow, actorUserId);
    }

    public void LinkRelatedCorrespondence(Guid relatedId)
    {
        if (relatedId == Id)
        {
            throw new DomainRuleException("BR-SELF-LINK", "لا يمكن ربط المعاملة بنفسها.");
        }
        RelatedCorrespondenceId = relatedId;
    }

    public void Settle(Guid? relatedCorrespondenceId, string? settlementNote, DateTime utcNow, Guid actorUserId)
    {
        if (IsSettled)
        {
            throw new DomainRuleException("BR-ALREADY-SETTLED", "تم تسديد هذه المعاملة مسبقاً.");
        }

        if (relatedCorrespondenceId.HasValue && relatedCorrespondenceId.Value == Id)
        {
            throw new DomainRuleException("BR-SELF-LINK", "لا يمكن ربط المعاملة بنفسها.");
        }

        CorrespondenceStateMachine.EnsureTransitionAllowed(Status, CorrespondenceStatus.Settled);

        IsSettled = true;
        SettledAtUtc = utcNow;
        SettledByUserId = actorUserId;
        SettlementNote = settlementNote?.Trim();
        RelatedCorrespondenceId = relatedCorrespondenceId;
        ReplyStatusAr = "مسددة ومربوطة";
        Status = CorrespondenceStatus.Settled;
        MarkUpdated(utcNow, actorUserId);
    }

    public void SetSignedQrPayload(string signedPayload) => SignedQrPayload = signedPayload;

    public void TransferHolder(
        Guid departmentId,
        Guid? sectionId,
        Guid? employeeId,
        Guid? userId,
        Guid? routingId,
        DateTime utcNow,
        Guid actorUserId)
    {
        WaitingBatchGroupId = null;
        WaitingMode = null;
        WaitingReturnToDepartmentId = null;
        WaitingReturnToSectionId = null;
        WaitingReturnToEmployeeId = null;
        WaitingReturnToUserId = null;
        WaitingReturnToRoutingId = null;

        CurrentHolderDepartmentId = departmentId;
        CurrentHolderSectionId = sectionId;
        CurrentHolderEmployeeId = employeeId;
        CurrentHolderUserId = userId;
        CurrentHolderRoutingId = routingId;
        CurrentHolderSinceUtc = utcNow;
        MarkUpdated(utcNow, actorUserId);
    }

    public void EnterWaitingState(
        Guid batchGroupId,
        RoutingMode mode,
        Guid? returnToDepartmentId,
        Guid? returnToSectionId,
        Guid? returnToEmployeeId,
        Guid? returnToUserId,
        Guid? returnToRoutingId,
        DateTime utcNow,
        Guid actorUserId)
    {
        if (mode is not (RoutingMode.SharedNeedsReply or RoutingMode.SharedForInfo or RoutingMode.InternalAssignment))
        {
            throw new DomainRuleException("BR-WAIT-MODE", "وضع الانتظار صالح فقط للإحالة المشتركة أو التكليف الداخلي.");
        }

        // Sender immediately loses responsibility while waiting
        CurrentHolderDepartmentId = null;
        CurrentHolderSectionId = null;
        CurrentHolderEmployeeId = null;
        CurrentHolderUserId = null;
        CurrentHolderRoutingId = null;
        CurrentHolderSinceUtc = null;

        WaitingBatchGroupId = batchGroupId;
        WaitingMode = mode;
        WaitingReturnToDepartmentId = mode == RoutingMode.SharedForInfo ? null : returnToDepartmentId;
        WaitingReturnToSectionId = mode == RoutingMode.SharedForInfo ? null : returnToSectionId;
        WaitingReturnToEmployeeId = mode == RoutingMode.SharedForInfo ? null : returnToEmployeeId;
        WaitingReturnToUserId = mode == RoutingMode.SharedForInfo ? null : returnToUserId;
        WaitingReturnToRoutingId = mode == RoutingMode.SharedForInfo ? null : returnToRoutingId;
        MarkUpdated(utcNow, actorUserId);
    }

    public void ClearWaitingAndRestoreHolder(DateTime utcNow, Guid actorUserId)
    {
        if (!WaitingReturnToDepartmentId.HasValue && !WaitingReturnToUserId.HasValue)
        {
            throw new DomainRuleException("BR-WAIT-RETURN", "لا توجد جهة سابقة لإعادة المسؤولية إليها.");
        }

        CurrentHolderDepartmentId = WaitingReturnToDepartmentId;
        CurrentHolderSectionId = WaitingReturnToSectionId;
        CurrentHolderEmployeeId = WaitingReturnToEmployeeId;
        CurrentHolderUserId = WaitingReturnToUserId;
        CurrentHolderRoutingId = WaitingReturnToRoutingId;
        CurrentHolderSinceUtc = utcNow;

        WaitingBatchGroupId = null;
        WaitingMode = null;
        WaitingReturnToDepartmentId = null;
        WaitingReturnToSectionId = null;
        WaitingReturnToEmployeeId = null;
        WaitingReturnToUserId = null;
        WaitingReturnToRoutingId = null;
        if (Status == CorrespondenceStatus.Routed)
        {
            Status = CorrespondenceStatus.Replied;
        }
        MarkUpdated(utcNow, actorUserId);
    }

    public void ArchiveElectronically(DateTime utcNow, Guid actorUserId)
    {
        if (Status is CorrespondenceStatus.Archived or CorrespondenceStatus.Closed)
        {
            throw new DomainRuleException("BR-ALREADY-ARCHIVED", "تمت أرشفة هذه المعاملة مسبقاً.");
        }

        CurrentHolderDepartmentId = null;
        CurrentHolderSectionId = null;
        CurrentHolderEmployeeId = null;
        CurrentHolderUserId = null;
        CurrentHolderRoutingId = null;
        CurrentHolderSinceUtc = null;

        WaitingBatchGroupId = null;
        WaitingMode = null;
        WaitingReturnToDepartmentId = null;
        WaitingReturnToSectionId = null;
        WaitingReturnToEmployeeId = null;
        WaitingReturnToUserId = null;
        WaitingReturnToRoutingId = null;

        ElectronicallyArchivedAtUtc = utcNow;
        ElectronicallyArchivedByUserId = actorUserId;
        Status = CorrespondenceStatus.Archived;
        MarkUpdated(utcNow, actorUserId);
    }

    public void UpdateMetadata(
        string subject,
        string? summaryAr,
        string? searchTags,
        string classificationAr,
        PriorityLevel priority,
        SecrecyLevel secrecyLevel,
        Guid? externalEntityId,
        string? externalReferenceNumber,
        DateOnly? externalDocumentDate,
        bool needsReply,
        DateTime utcNow,
        Guid actorUserId)
    {
        Subject = subject.Trim();
        SubjectNormalized = ArabicTextNormalizer.Normalize(Subject);
        SummaryAr = summaryAr?.Trim();
        SearchTags = searchTags?.Trim();
        SearchTagsNormalized = string.IsNullOrWhiteSpace(SearchTags) ? null : ArabicTextNormalizer.Normalize(SearchTags);
        ClassificationAr = classificationAr.Trim();
        Priority = priority;
        SecrecyLevel = secrecyLevel;
        ExternalEntityId = externalEntityId;
        ExternalReferenceNumber = externalReferenceNumber?.Trim();
        ExternalDocumentDate = externalDocumentDate;
        NeedsReply = needsReply;
        MarkUpdated(utcNow, actorUserId);
    }
}
