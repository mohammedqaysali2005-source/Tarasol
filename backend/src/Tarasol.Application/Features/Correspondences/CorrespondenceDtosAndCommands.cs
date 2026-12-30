using FluentValidation;
using MediatR;
using Tarasol.Application.Common.Exceptions;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Application.Common.Models;
using Tarasol.Domain.Common;
using Tarasol.Domain.Constants;
using Tarasol.Domain.Entities.Core;
using Tarasol.Domain.Entities.Ops;
using Tarasol.Domain.Enums;
using Tarasol.Domain.Exceptions;
using Tarasol.Domain.Services;
using Tarasol.Domain.ValueObjects;

namespace Tarasol.Application.Features.Correspondences;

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
    DateTimeOffset RegisteredAtUtc,
    string RegisteredHijriDate,
    DateTimeOffset? DueDateUtc,
    string? DueDateHijri,
    bool IsRoutingLocked,
    string? LockReason,
    bool NeedsReply,
    string? ReplyStatusAr,
    bool IsDelivered,
    bool IsSettled,
    Guid OwnerDepartmentId,
    string OwnerDepartmentNameAr,
    string? ExternalEntityNameAr,
    string SlaHealthState,
    int WorkdaysRemaining,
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
    string InstructionText,
    RoutingStatus Status,
    DateTimeOffset SentAtUtc,
    string SentHijriDate,
    DateTimeOffset? ReceivedAtUtc,
    DateTimeOffset? CompletedAtUtc,
    DateTimeOffset? StepDueDateUtc,
    byte EscalationLevel,
    RoutingMode RoutingMode = RoutingMode.ExclusiveTransfer,
    Guid? ParentRoutingId = null,
    Guid? BatchGroupId = null,
    string? FromUserNameAr = null,
    string? ReceivedByUserNameAr = null,
    string? ActedOnBehalfOfNameAr = null,
    DateTimeOffset? RepliedAtUtc = null,
    string? ReplyText = null,
    string? ReturnReason = null,
    DateTimeOffset? ArchivedCopyAtUtc = null,
    bool IsOverdue = false);

public sealed record CorrespondenceNoteDto(
    Guid Id,
    Guid AuthorUserId,
    Guid AuthorDepartmentId,
    string NoteText,
    bool IsConfidential,
    bool IsOfficialDecision,
    DateTimeOffset CreatedAtUtc);

public sealed record CorrespondenceAttachmentDto(
    Guid Id,
    string OriginalFileName,
    string MimeType,
    long SizeBytes,
    string Sha256Hash,
    int PageCount,
    AttachmentScanMode ScanMode,
    bool IsPrimaryDocument,
    DateTimeOffset UploadedAtUtc,
    int VersionNumber,
    bool IsSignedImmutable = false);

public sealed record CorrespondenceHistoryDto(
    Guid Id,
    DateTimeOffset OccurredAtUtc,
    string OccurredHijriDate,
    string ActorNameAr,
    string EventType,
    string DescriptionAr);

public sealed record CorrespondenceRecipientInput(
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

public sealed record CorrespondenceDetailDto(
    Guid Id,
    string RegistryNumber,
    int SequenceNumber,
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
    DateTimeOffset RegisteredAtUtc,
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
    DateTimeOffset? DueDateUtc,
    string? DueDateHijri,
    string? DueDateLastChangeReason,
    int DueDateChangeCount,
    bool IsRoutingLocked,
    string? LockReason,
    bool NeedsReply,
    string? ReplyStatusAr,
    bool IsDelivered,
    DateTimeOffset? DeliveredAtUtc,
    bool IsSettled,
    DateTimeOffset? SettledAtUtc,
    string? SettlementNote,
    Guid? RelatedCorrespondenceId,
    string? SignedQrPayload,
    string SlaHealthState,
    int WorkdaysRemaining,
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

public sealed record InitialRoutingTargetInput(
    Guid ToDepartmentId,
    Guid? ToSectionId,
    Guid? ToEmployeeId,
    bool IsPrimary,
    RoutingActionType ActionType,
    string InstructionText,
    int? StepWorkdays);

public sealed record CreateCorrespondenceCommand(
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
    Guid? OwnerDepartmentId,
    Guid? OwnerSectionId,
    Guid? AssignedEmployeeId,
    int? CustomDueWorkdays,
    bool NeedsReply,
    IReadOnlyList<InitialRoutingTargetInput>? InitialRoutings = null,
    IReadOnlyList<CorrespondenceRecipientInput>? Recipients = null,
    Guid? RelatedCorrespondenceId = null) : IRequest<CorrespondenceDetailDto>;

public sealed class CreateCorrespondenceCommandValidator : AbstractValidator<CreateCorrespondenceCommand>
{
    public CreateCorrespondenceCommandValidator()
    {
        RuleFor(x => x.Subject).NotEmpty().WithMessage("موضوع المعاملة مطلوب.").MaximumLength(500);
        RuleFor(x => x.SummaryAr).MaximumLength(2000).When(x => x.SummaryAr != null);
        RuleFor(x => x.SearchTags).MaximumLength(400).When(x => x.SearchTags != null);
        RuleFor(x => x.ClassificationAr).NotEmpty().MaximumLength(60);
        RuleFor(x => x.SourceTypeAr).NotEmpty().MaximumLength(40);
        RuleFor(x => x.ExternalReferenceNumber).MaximumLength(100).When(x => x.ExternalReferenceNumber != null);
        RuleFor(x => x.CustomDueWorkdays).InclusiveBetween(1, 365).When(x => x.CustomDueWorkdays.HasValue);
        RuleForEach(x => x.InitialRoutings).ChildRules(r =>
        {
            r.RuleFor(t => t.ToDepartmentId).NotEmpty();
            r.RuleFor(t => t.ActionType).IsInEnum();
            r.RuleFor(t => t.InstructionText).NotEmpty().MaximumLength(1000);
            r.RuleFor(t => t.StepWorkdays).InclusiveBetween(1, 60).When(t => t.StepWorkdays.HasValue);
        });
        RuleForEach(x => x.Recipients).ChildRules(rec =>
        {
            rec.RuleFor(t => t.ExternalEntityId).NotEmpty();
            rec.RuleFor(t => t.RecipientRole).IsInEnum();
        });
    }
}

public sealed record GetCorrespondencesQuery(
    CorrespondenceDirection? Direction = null,
    CorrespondenceStatus? Status = null,
    PriorityLevel? Priority = null,
    SecrecyLevel? SecrecyLevel = null,
    short? HijriYear = null,
    Guid? DepartmentId = null,
    string? Search = null,
    bool OverdueOnly = false,
    bool LockedOnly = false,
    bool NeedsReplyOnly = false,
    bool UnreadOnly = false,
    string Queue = "All",
    int Page = 1,
    int PageSize = 25,
    DateTime? FromUtc = null,
    DateTime? ToUtc = null) : IRequest<PagedResult<CorrespondenceListItemDto>>;

public sealed record GetCorrespondenceByIdQuery(Guid Id) : IRequest<CorrespondenceDetailDto>;

public sealed record UpdateCorrespondenceCommand(
    Guid Id,
    string Subject,
    string? SummaryAr,
    string? SearchTags,
    string ClassificationAr,
    PriorityLevel Priority,
    SecrecyLevel SecrecyLevel,
    Guid? ExternalEntityId,
    string? ExternalReferenceNumber,
    DateOnly? ExternalDocumentDate,
    bool NeedsReply) : IRequest<Unit>;

public sealed record LockRoutingCommand(Guid Id, string ReasonAr) : IRequest<Unit>;
public sealed record UnlockRoutingCommand(Guid Id, string? ReasonAr = null) : IRequest<Unit>;
public sealed record ExtendDueDateCommand(Guid Id, int AdditionalWorkdays, string ReasonAr) : IRequest<DateTimeOffset>;
public sealed record MarkDeliveredCommand(Guid Id) : IRequest<Unit>;
public sealed record SettleCorrespondenceCommand(Guid Id, Guid? RelatedCorrespondenceId, string? SettlementNote) : IRequest<Unit>;
public sealed record AddCorrespondenceNoteCommand(Guid Id, string NoteText, bool IsConfidential, bool IsOfficialDecision) : IRequest<CorrespondenceNoteDto>;
public sealed record MarkRecipientDeliveredCommand(Guid CorrespondenceId, Guid RecipientId, string? RecipientName, string? ReceiptCode) : IRequest<Unit>;
public sealed record SoftDeleteCorrespondenceCommand(Guid Id) : IRequest<Unit>;
public sealed record ArchiveElectronicCommand(Guid Id) : IRequest<Unit>;
public sealed record GetCorrespondenceTimelineQuery(Guid Id) : IRequest<CorrespondenceTimelineDto>;

public sealed class UpdateCorrespondenceCommandValidator : AbstractValidator<UpdateCorrespondenceCommand>
{
    public UpdateCorrespondenceCommandValidator()
    {
        RuleFor(x => x.Subject).NotEmpty().WithMessage("موضوع المعاملة مطلوب.").MaximumLength(500);
        RuleFor(x => x.SummaryAr).MaximumLength(2000).When(x => x.SummaryAr != null);
        RuleFor(x => x.SearchTags).MaximumLength(400).When(x => x.SearchTags != null);
        RuleFor(x => x.ClassificationAr).NotEmpty().MaximumLength(60);
        RuleFor(x => x.ExternalReferenceNumber).MaximumLength(100).When(x => x.ExternalReferenceNumber != null);
    }
}

public sealed class LockRoutingCommandValidator : AbstractValidator<LockRoutingCommand>
{
    public LockRoutingCommandValidator() => RuleFor(x => x.ReasonAr).NotEmpty().WithMessage("سبب القفل مطلوب.").MaximumLength(300);
}

public sealed class ExtendDueDateCommandValidator : AbstractValidator<ExtendDueDateCommand>
{
    public ExtendDueDateCommandValidator()
    {
        RuleFor(x => x.AdditionalWorkdays).InclusiveBetween(1, 60).WithMessage("أيام التمديد يجب أن تكون بين 1 و60 يوم عمل.");
        RuleFor(x => x.ReasonAr).NotEmpty().MaximumLength(300).WithMessage("سبب التمديد مطلوب.");
    }
}

public sealed class SettleCorrespondenceCommandValidator : AbstractValidator<SettleCorrespondenceCommand>
{
    public SettleCorrespondenceCommandValidator() => RuleFor(x => x.SettlementNote).MaximumLength(1000).When(x => x.SettlementNote != null);
}

public sealed class AddCorrespondenceNoteCommandValidator : AbstractValidator<AddCorrespondenceNoteCommand>
{
    public AddCorrespondenceNoteCommandValidator() => RuleFor(x => x.NoteText).NotEmpty().WithMessage("نص الملاحظة مطلوب.").MaximumLength(4000);
}

public sealed class MarkRecipientDeliveredCommandValidator : AbstractValidator<MarkRecipientDeliveredCommand>
{
    public MarkRecipientDeliveredCommandValidator()
    {
        RuleFor(x => x.RecipientName).MaximumLength(200).When(x => x.RecipientName != null);
        RuleFor(x => x.ReceiptCode).MaximumLength(100).When(x => x.ReceiptCode != null);
    }
}

public sealed class CorrespondenceHandlers :
    IRequestHandler<CreateCorrespondenceCommand, CorrespondenceDetailDto>,
    IRequestHandler<GetCorrespondencesQuery, PagedResult<CorrespondenceListItemDto>>,
    IRequestHandler<GetCorrespondenceByIdQuery, CorrespondenceDetailDto>,
    IRequestHandler<UpdateCorrespondenceCommand, Unit>,
    IRequestHandler<LockRoutingCommand, Unit>,
    IRequestHandler<UnlockRoutingCommand, Unit>,
    IRequestHandler<ExtendDueDateCommand, DateTimeOffset>,
    IRequestHandler<MarkDeliveredCommand, Unit>,
    IRequestHandler<MarkRecipientDeliveredCommand, Unit>,
    IRequestHandler<SettleCorrespondenceCommand, Unit>,
    IRequestHandler<AddCorrespondenceNoteCommand, CorrespondenceNoteDto>,
    IRequestHandler<SoftDeleteCorrespondenceCommand, Unit>,
    IRequestHandler<ArchiveElectronicCommand, Unit>,
    IRequestHandler<GetCorrespondenceTimelineQuery, CorrespondenceTimelineDto>
{
    private readonly IApplicationDbContext _db;
    private readonly IAsyncQueryExecutor _exec;
    private readonly ISequenceNumberGenerator _seq;
    private readonly IHijriClockService _hijriClock;
    private readonly ICorrespondenceVisibilityFilter _visibility;
    private readonly ICorrespondenceCustodyService _custody;
    private readonly ICurrentUserService _currentUser;
    private readonly IBarcodeGenerator _barcode;

    public CorrespondenceHandlers(
        IApplicationDbContext db,
        IAsyncQueryExecutor exec,
        ISequenceNumberGenerator seq,
        IHijriClockService hijriClock,
        ICorrespondenceVisibilityFilter visibility,
        ICorrespondenceCustodyService custody,
        ICurrentUserService currentUser,
        IBarcodeGenerator barcode)
    {
        _db = db;
        _exec = exec;
        _seq = seq;
        _hijriClock = hijriClock;
        _visibility = visibility;
        _custody = custody;
        _currentUser = currentUser;
        _barcode = barcode;
    }

    public async Task<CorrespondenceDetailDto> Handle(CreateCorrespondenceCommand request, CancellationToken ct)
    {
        var userId = _currentUser.UserId ?? throw new UnauthorizedAccessException();
        var (activeYear, todayHijri, serverUtcOffset, holidays) = await _hijriClock.GetCalendarContextAsync(ct);

        var hasYearWrite = await _exec.AnyAsync(
            _db.Query<Domain.Entities.Iam.UserYearAccess>().Where(y => y.UserId == userId && y.HijriYear == activeYear && y.CanRegister), ct);
        if (!hasYearWrite)
        {
            throw new ForbiddenAccessException("BR-YEAR-ACCESS", $"لا تملك صلاحية القيد في السنة الهجرية ({activeYear}).");
        }

        var ownerDeptId = request.OwnerDepartmentId ?? _currentUser.DepartmentId ?? throw new DomainRuleException("BR-DEPT-REQ", "الإدارة المالكة مطلوبة.");

        // M2-S01: Enforce clearance ceiling on creation
        if ((byte)request.SecrecyLevel > _currentUser.ClearanceLevel)
        {
            throw new ForbiddenAccessException("BR-CLEARANCE", "لا تملك التصريح الأمني الكافي لقيد معاملة بهذا المستوى من السرية.");
        }

        // M2-S01: Enforce organizational RLS scope on OwnerDepartmentId
        var scope = (RlsScopeLevel)_currentUser.RlsScopeLevel;
        if (scope != RlsScopeLevel.AuthorityWide)
        {
            var callerDeptId = _currentUser.DepartmentId ?? Guid.Empty;
            if (scope == RlsScopeLevel.DepartmentAndChildren)
            {
                var allDepts = await _exec.ToListAsync(
                    _db.Query<Domain.Entities.Iam.Department>().Select(d => new { d.Id, d.ParentDepartmentId }), ct);
                var allowedDepts = new HashSet<Guid> { callerDeptId };
                var added = true;
                while (added)
                {
                    added = false;
                    foreach (var d in allDepts)
                    {
                        if (d.ParentDepartmentId.HasValue && allowedDepts.Contains(d.ParentDepartmentId.Value) && allowedDepts.Add(d.Id))
                            added = true;
                    }
                }
                if (!allowedDepts.Contains(ownerDeptId))
                {
                    throw new ForbiddenAccessException("BR-RLS-DEPT", "لا تملك صلاحية قيد معاملة باسم إدارة خارج نطاقك التنظيمي.");
                }
            }
            else if (ownerDeptId != callerDeptId)
            {
                throw new ForbiddenAccessException("BR-RLS-DEPT", "لا تملك صلاحية قيد معاملة باسم إدارة أخرى.");
            }
        }

        var deptActive = await _exec.AnyAsync(
            _db.Query<Domain.Entities.Iam.Department>().Where(d => d.Id == ownerDeptId && d.IsActive), ct);
        if (!deptActive)
        {
            throw new NotFoundException(nameof(Domain.Entities.Iam.Department), ownerDeptId);
        }

        var ownerSectionId = request.OwnerSectionId
            ?? (ownerDeptId == _currentUser.DepartmentId ? _currentUser.SectionId : null);
        if (ownerSectionId.HasValue && ownerSectionId.Value != Guid.Empty)
        {
            var secBelongs = await _exec.AnyAsync(
                _db.Query<Domain.Entities.Iam.Section>().Where(s => s.Id == ownerSectionId.Value && s.DepartmentId == ownerDeptId && s.IsActive), ct);
            if (!secBelongs)
            {
                throw new DomainRuleException("BR-ORG-SECTION", "القسم المختار لا يتبع الإدارة المالكة أو غير نشط.");
            }
        }
        else
        {
            ownerSectionId = null;
        }

        if (request.AssignedEmployeeId.HasValue)
        {
            var empBelongs = await _exec.AnyAsync(
                _db.Query<Domain.Entities.Iam.Employee>().Where(e => e.Id == request.AssignedEmployeeId.Value && e.DepartmentId == ownerDeptId && e.IsActive), ct);
            if (!empBelongs)
            {
                throw new DomainRuleException("BR-ORG-EMP", "الموظف المسند إليه لا يتبع الإدارة المالكة أو غير نشط.");
            }
        }

        // M2-B01: Validate EVERYTHING (recipients, related correspondence, external entity, initial routings)
        // BEFORE consuming an atomic SQL sequence number, eliminating sequence gaps from validation errors!
        if (request.RelatedCorrespondenceId.HasValue && request.RelatedCorrespondenceId.Value != Guid.Empty)
        {
            if (!await _visibility.CanAccessCorrespondenceAsync(request.RelatedCorrespondenceId.Value, ct))
            {
                throw new NotFoundException(nameof(Correspondence), request.RelatedCorrespondenceId.Value);
            }
        }

        var effectivePrimaryExtId = request.ExternalEntityId
            ?? request.Recipients?.FirstOrDefault(r => r.RecipientRole == RecipientRole.PrimaryOriginal)?.ExternalEntityId
            ?? request.Recipients?.FirstOrDefault()?.ExternalEntityId;

        if (effectivePrimaryExtId.HasValue)
        {
            var extOk = await _exec.AnyAsync(
                _db.Query<ExternalEntity>().Where(e => e.Id == effectivePrimaryExtId.Value && e.IsActive), ct);
            if (!extOk)
            {
                throw new NotFoundException(nameof(ExternalEntity), effectivePrimaryExtId.Value);
            }
        }

        List<CorrespondenceRecipientInput>? distinctRecipients = null;
        if (request.Recipients is { Count: > 0 })
        {
            distinctRecipients = request.Recipients
                .GroupBy(r => r.ExternalEntityId)
                .Select(g => g.First())
                .ToList();
            if (distinctRecipients.Count(r => r.RecipientRole == RecipientRole.PrimaryOriginal) > 1)
            {
                throw new DomainRuleException("BR-RECIPIENT-PRIMARY", "يُسمح بجهة مستلمة أصلية واحدة فقط والبقية كجهات صورة (CcCopy).");
            }
            foreach (var rec in distinctRecipients)
            {
                var recExtOk = await _exec.AnyAsync(
                    _db.Query<ExternalEntity>().Where(e => e.Id == rec.ExternalEntityId && e.IsActive), ct);
                if (!recExtOk)
                {
                    throw new NotFoundException(nameof(ExternalEntity), rec.ExternalEntityId);
                }
            }
        }

        var validatedInitTargets = new List<(InitialRoutingTargetInput Input, ResolvedRoutingRecipient Recipient, RoutingMode Mode)>();
        RoutingMode? initialBatchMode = null;
        if (request.InitialRoutings is { Count: > 0 })
        {
            var hasCc = request.InitialRoutings.Any(r => r.ActionType == RoutingActionType.CcCopy);
            var hasExec = request.InitialRoutings.Any(r => r.ActionType != RoutingActionType.CcCopy);
            initialBatchMode = request.InitialRoutings.Count == 1
                ? (hasCc ? RoutingMode.SharedForInfo : RoutingMode.ExclusiveTransfer)
                : (!hasExec ? RoutingMode.SharedForInfo : RoutingMode.SharedNeedsReply);

            var initKeys = new HashSet<(Guid, Guid?, Guid?)>();
            foreach (var r in request.InitialRoutings)
            {
                var recipient = await _custody.ResolveRecipientAsync(r.ToDepartmentId, r.ToSectionId, r.ToEmployeeId, ct);
                if (!initKeys.Add((recipient.DepartmentId, recipient.SectionId, recipient.EmployeeId)))
                {
                    throw new DomainRuleException("BR-ROUTE-DUP-BATCH", "تم تكرار نفس الجهة أو الموظف ضمن الإحالات المبدئية.");
                }
                var rowMode = r.ActionType == RoutingActionType.CcCopy
                    ? RoutingMode.SharedForInfo
                    : (request.InitialRoutings.Count == 1 ? RoutingMode.ExclusiveTransfer : RoutingMode.SharedNeedsReply);
                await _custody.EnsureRoutingRuleAllowedAsync(ownerDeptId, _currentUser.RoleCode, recipient.DepartmentId, recipient.RoleCode, rowMode, ct);
                validatedInitTargets.Add((r, recipient, rowMode));
            }
        }

        // Now all validations passed -> consume atomic SQL sequence number!
        var (seqNum, regNumber) = await _seq.NextRegistryNumberAsync(activeYear, request.Direction, request.SecrecyLevel, ct);

        var slaDays = request.CustomDueWorkdays;
        if (!slaDays.HasValue)
        {
            var policy = await _exec.FirstOrDefaultAsync(
                _db.Query<Domain.Entities.Config.SlaPolicy>()
                    .Where(p => p.IsActive && p.Priority == request.Priority && (p.Direction == request.Direction || p.Direction == null))
                    .OrderByDescending(p => p.Direction.HasValue),
                ct);
            slaDays = policy?.TargetResponseWorkdays ?? 5;
        }

        var dueOffset = WorkdayCalculator.ComputeDueDateUtc(serverUtcOffset, slaDays.Value, holidays);
        var dueHijri = await _hijriClock.ToHijriIsoAsync(dueOffset, ct);

        var corr = new Correspondence(
            regNumber,
            seqNum,
            activeYear,
            request.Direction,
            request.ClassificationAr,
            request.SourceTypeAr,
            request.Subject,
            request.SummaryAr,
            request.SearchTags,
            effectivePrimaryExtId,
            request.ExternalReferenceNumber,
            request.ExternalDocumentDate,
            serverUtcOffset.UtcDateTime,
            todayHijri,
            request.Priority,
            request.SecrecyLevel,
            ownerDeptId,
            ownerSectionId,
            request.AssignedEmployeeId,
            userId,
            dueOffset.UtcDateTime,
            dueHijri,
            request.NeedsReply);

        if (request.RelatedCorrespondenceId.HasValue && request.RelatedCorrespondenceId.Value != Guid.Empty)
        {
            corr.LinkRelatedCorrespondence(request.RelatedCorrespondenceId.Value);
            _db.Add(new CorrespondenceLink(
                corr.Id,
                request.RelatedCorrespondenceId.Value,
                "رد على معاملة",
                "ربط تلقائي عند إنشاء الصادر الجوابي",
                serverUtcOffset.UtcDateTime,
                userId));
        }

        var qrPayload = _barcode.GenerateSignedQrPayload(regNumber, activeYear, serverUtcOffset);
        corr.SetSignedQrPayload(qrPayload);

        _db.Add(corr);
        _db.Add(new CorrespondenceReadReceipt(corr.Id, userId, serverUtcOffset.UtcDateTime));
        _db.Add(new CorrespondenceHistoryEntry(
            corr.Id,
            serverUtcOffset.UtcDateTime,
            todayHijri,
            userId,
            _currentUser.Username ?? "موظف",
            "Create",
            request.RelatedCorrespondenceId.HasValue
                ? $"تم قيد المعاملة برقم ({regNumber}) وربطها بمعاملة مرجعية"
                : $"تم قيد المعاملة برقم ({regNumber})"));

        if (distinctRecipients is { Count: > 0 })
        {
            foreach (var rec in distinctRecipients)
            {
                _db.Add(new CorrespondenceRecipient(corr.Id, rec.ExternalEntityId, rec.RecipientRole, serverUtcOffset.UtcDateTime, userId));
            }
        }
        else if (effectivePrimaryExtId.HasValue && request.Direction == CorrespondenceDirection.Outbound)
        {
            _db.Add(new CorrespondenceRecipient(corr.Id, effectivePrimaryExtId.Value, RecipientRole.PrimaryOriginal, serverUtcOffset.UtcDateTime, userId));
        }

        if (validatedInitTargets.Count > 0)
        {
            var effectiveMode = initialBatchMode ?? RoutingMode.ExclusiveTransfer;
            var batchGroupId = effectiveMode == RoutingMode.ExclusiveTransfer ? (Guid?)null : Guid.NewGuid();
            var createdInitIds = new List<Guid>(validatedInitTargets.Count);

            var order = 1;
            foreach (var (r, recipient, rowMode) in validatedInitTargets)
            {
                DateTime? stepDueUtc = r.StepWorkdays.HasValue
                    ? WorkdayCalculator.ComputeDueDateUtc(serverUtcOffset, r.StepWorkdays.Value, holidays).UtcDateTime
                    : dueOffset.UtcDateTime;

                var isPrimaryRow = rowMode != RoutingMode.SharedForInfo;
                var routing = new CorrespondenceRouting(
                    corr.Id,
                    order++,
                    userId,
                    ownerDeptId,
                    recipient.DepartmentId,
                    recipient.SectionId,
                    recipient.EmployeeId,
                    isPrimaryRow,
                    r.ActionType,
                    r.InstructionText,
                    serverUtcOffset.UtcDateTime,
                    todayHijri,
                    stepDueUtc,
                    deliveryManifestNumber: null,
                    routingMode: rowMode,
                    parentRoutingId: null,
                    batchGroupId: batchGroupId);

                _db.Add(routing);
                createdInitIds.Add(routing.Id);

                _db.Add(new NotificationItem(
                    recipient.UserId,
                    corr.Id,
                    "Routing",
                    $"{RoutingWorkflowPolicy.GetRoutingModeLabelAr(rowMode)}: {corr.RegistryNumber}",
                    $"{corr.Subject} — {r.InstructionText}",
                    corr.Priority >= PriorityLevel.Urgent ? "Urgent" : "Info",
                    serverUtcOffset.UtcDateTime));

                _db.Add(new OutboxMessage(
                    serverUtcOffset.UtcDateTime,
                    "RoutingReceived",
                    System.Text.Json.JsonSerializer.Serialize(new
                    {
                        TargetUserId = recipient.UserId.ToString(),
                        TargetDepartmentId = (string?)null,
                        TargetSectionId = (string?)null,
                        routingId = routing.Id,
                        correspondenceId = corr.Id,
                        registryNumber = corr.RegistryNumber,
                        subject = corr.Subject,
                        fromUserName = _currentUser.Username ?? "موظف",
                        isPrimary = isPrimaryRow,
                        routingMode = rowMode.ToString(),
                        replyRequired = rowMode == RoutingMode.SharedNeedsReply,
                        dueDateUtc = stepDueUtc,
                        serverTimestampUtc = serverUtcOffset
                    })));
            }

            if (effectiveMode == RoutingMode.ExclusiveTransfer && validatedInitTargets.Count == 1)
            {
                var first = validatedInitTargets[0].Recipient;
                corr.TransferHolder(first.DepartmentId, first.SectionId, first.EmployeeId, first.UserId, createdInitIds[0], serverUtcOffset.UtcDateTime, userId);
            }
            else if (effectiveMode == RoutingMode.SharedNeedsReply)
            {
                corr.EnterWaitingState(batchGroupId!.Value, RoutingMode.SharedNeedsReply, ownerDeptId, ownerSectionId, request.AssignedEmployeeId, userId, null, serverUtcOffset.UtcDateTime, userId);
            }
            else if (effectiveMode == RoutingMode.SharedForInfo)
            {
                corr.EnterWaitingState(batchGroupId!.Value, RoutingMode.SharedForInfo, null, null, null, null, null, serverUtcOffset.UtcDateTime, userId);
            }

            _db.Add(new CorrespondenceHistoryEntry(
                corr.Id, serverUtcOffset.UtcDateTime, todayHijri, userId, _currentUser.Username ?? "موظف",
                "Route", $"تمت إحالة المعاملة عند القيد إلى {validatedInitTargets.Count} وجهة"));
            corr.TransitionStatus(CorrespondenceStatus.Routed, serverUtcOffset.UtcDateTime, userId);
        }

        await _db.SaveChangesAsync(ct);
        return await BuildDetailAsync(corr.Id, ct);
    }

    public async Task<PagedResult<CorrespondenceListItemDto>> Handle(GetCorrespondencesQuery req, CancellationToken ct)
    {
        var userId = _currentUser.UserId ?? Guid.Empty;
        var empId = _currentUser.EmployeeId ?? Guid.Empty;
        var deptId = _currentUser.DepartmentId ?? Guid.Empty;

        var filtered = await _visibility.ApplyVisibilityFilterAsync(_db.Query<Correspondence>(), ct);

        if (req.Direction.HasValue) filtered = filtered.Where(c => c.Direction == req.Direction.Value);
        if (req.Status.HasValue) filtered = filtered.Where(c => c.Status == req.Status.Value);
        if (req.Priority.HasValue) filtered = filtered.Where(c => c.Priority == req.Priority.Value);
        if (req.SecrecyLevel.HasValue) filtered = filtered.Where(c => c.SecrecyLevel == req.SecrecyLevel.Value);
        if (req.HijriYear.HasValue) filtered = filtered.Where(c => c.HijriYear == req.HijriYear.Value);
        if (req.DepartmentId.HasValue) filtered = filtered.Where(c => c.OwnerDepartmentId == req.DepartmentId.Value);
        if (req.FromUtc.HasValue) filtered = filtered.Where(c => c.RegisteredAtUtc >= req.FromUtc.Value);
        if (req.ToUtc.HasValue) filtered = filtered.Where(c => c.RegisteredAtUtc < req.ToUtc.Value);
        if (req.LockedOnly) filtered = filtered.Where(c => c.IsRoutingLocked);
        if (req.NeedsReplyOnly) filtered = filtered.Where(c => c.NeedsReply && !c.IsSettled);
        if (req.UnreadOnly) filtered = filtered.Where(c => !c.ReadReceipts.Any(rr => rr.UserId == userId));

        var (_, _, serverUtcOffset, holidays) = await _hijriClock.GetCalendarContextAsync(ct);
        var nowUtc = serverUtcOffset.UtcDateTime;
        if (req.OverdueOnly)
        {
            filtered = filtered.Where(c => !c.IsSettled && c.Status != CorrespondenceStatus.Archived && c.Status != CorrespondenceStatus.Closed && (
                (c.DueDateUtc.HasValue && c.DueDateUtc.Value < nowUtc) ||
                c.Routings.Any(r => !r.IsDeleted && r.Status != RoutingStatus.Completed && r.Status != RoutingStatus.Returned && r.Status != RoutingStatus.ArchivedCopy && r.StepDueDateUtc.HasValue && r.StepDueDateUtc.Value < nowUtc)));
        }

        var activeDel = await _exec.ToListAsync(
            _db.Query<AuthorityDelegation>()
                .Where(d => d.DelegateUserId == userId && !d.IsCancelled && d.IncludesRoutingReply && d.StartDateUtc <= nowUtc && d.EndDateUtc >= nowUtc)
                .Select(d => new { d.DelegatorUserId, d.DepartmentId }),
            ct);
        var delUserIds = activeDel.Select(d => d.DelegatorUserId).Distinct().ToList();
        var delDeptIds = activeDel.Select(d => d.DepartmentId).Distinct().ToList();
        var delEmpIds = new List<Guid>();
        if (delUserIds.Count > 0)
        {
            var delUsers = await _exec.ToListAsync(
                _db.Query<Domain.Entities.Iam.User>()
                    .Where(u => delUserIds.Contains(u.Id) && u.IsActive && !u.IsDeleted)
                    .Select(u => new { u.EmployeeId }),
                ct);
            delEmpIds.AddRange(delUsers.Select(u => u.EmployeeId).Distinct());
        }

        var secId = _currentUser.SectionId ?? Guid.Empty;
        filtered = req.Queue?.Trim().ToLowerInvariant() switch
        {
            "assignedtome" => filtered.Where(c =>
                !c.IsSettled && c.Status != CorrespondenceStatus.Archived && c.Status != CorrespondenceStatus.Closed && (
                c.CurrentHolderUserId == userId ||
                (empId != Guid.Empty && c.CurrentHolderEmployeeId == empId) ||
                (c.CurrentHolderUserId.HasValue && delUserIds.Contains(c.CurrentHolderUserId.Value)) ||
                (c.CurrentHolderEmployeeId.HasValue && delEmpIds.Contains(c.CurrentHolderEmployeeId.Value)) ||
                c.Routings.Any(r => !r.IsDeleted &&
                    r.Status != RoutingStatus.Completed &&
                    r.Status != RoutingStatus.Returned &&
                    r.Status != RoutingStatus.ArchivedCopy && (
                        (empId != Guid.Empty && r.ToEmployeeId == empId) ||
                        (r.ToEmployeeId.HasValue && delEmpIds.Contains(r.ToEmployeeId.Value)) ||
                        (!r.ToEmployeeId.HasValue && r.ToSectionId.HasValue && r.ToSectionId == secId && r.ToDepartmentId == deptId) ||
                        (!r.ToEmployeeId.HasValue && !r.ToSectionId.HasValue && r.ToDepartmentId == deptId))))),
            "assignedbyme" => filtered.Where(c => c.Routings.Any(r => !r.IsDeleted && (r.FromUserId == userId || delUserIds.Contains(r.FromUserId)))),
            "awaitingmyreply" => filtered.Where(c =>
                !c.IsSettled && c.Status != CorrespondenceStatus.Archived && c.Status != CorrespondenceStatus.Closed &&
                c.Routings.Any(r => !r.IsDeleted &&
                    (r.RoutingMode == RoutingMode.SharedNeedsReply || r.RoutingMode == RoutingMode.InternalAssignment) &&
                    r.Status != RoutingStatus.Completed &&
                    r.Status != RoutingStatus.Returned && (
                        (empId != Guid.Empty && r.ToEmployeeId == empId) ||
                        (r.ToEmployeeId.HasValue && delEmpIds.Contains(r.ToEmployeeId.Value)) ||
                        (!r.ToEmployeeId.HasValue && r.ToSectionId.HasValue && r.ToSectionId == secId && r.ToDepartmentId == deptId) ||
                        (!r.ToEmployeeId.HasValue && !r.ToSectionId.HasValue && r.ToDepartmentId == deptId)))),
            "awaitingothers" => filtered.Where(c =>
                !c.IsSettled && c.Status != CorrespondenceStatus.Archived && c.Status != CorrespondenceStatus.Closed && (
                (c.WaitingBatchGroupId != null && (c.WaitingReturnToUserId == userId || (c.WaitingReturnToUserId.HasValue && delUserIds.Contains(c.WaitingReturnToUserId.Value)))) ||
                c.Routings.Any(r => !r.IsDeleted &&
                    (r.FromUserId == userId || delUserIds.Contains(r.FromUserId)) &&
                    (r.RoutingMode == RoutingMode.SharedNeedsReply || r.RoutingMode == RoutingMode.SharedForInfo || r.RoutingMode == RoutingMode.InternalAssignment) &&
                    r.Status != RoutingStatus.Completed &&
                    r.Status != RoutingStatus.Returned &&
                    r.Status != RoutingStatus.ArchivedCopy))),
            _ => filtered
        };

        if (!string.IsNullOrWhiteSpace(req.Search))
        {
            var termRaw = req.Search.Trim();
            var norm = ArabicTextNormalizer.Normalize(termRaw);
            filtered = filtered.Where(c =>
                c.RegistryNumber.Contains(termRaw) ||
                c.SubjectNormalized.Contains(norm) ||
                (c.SummaryAr != null && c.SummaryAr.Contains(termRaw)) ||
                c.OwnerDepartment.NameAr.Contains(termRaw) ||
                (c.ExternalEntity != null && c.ExternalEntity.NameNormalized.Contains(norm)) ||
                (c.SearchTagsNormalized != null && c.SearchTagsNormalized.Contains(norm)) ||
                (c.ExternalReferenceNumber != null && c.ExternalReferenceNumber.Contains(termRaw)));
        }

        var page = Math.Max(1, req.Page);
        var pageSize = Math.Clamp(req.PageSize, 1, 100);
        var total = await _exec.CountAsync(filtered, ct);

        var rows = await _exec.ToListAsync(
            filtered
                .OrderByDescending(c => c.RegisteredAtUtc)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(c => new
                {
                    c.Id,
                    c.RegistryNumber,
                    c.HijriYear,
                    c.Direction,
                    c.ClassificationAr,
                    c.SourceTypeAr,
                    c.Subject,
                    c.Status,
                    c.Priority,
                    c.SecrecyLevel,
                    c.RegisteredAtUtc,
                    c.RegisteredHijriDate,
                    c.DueDateUtc,
                    c.DueDateHijri,
                    c.IsRoutingLocked,
                    c.LockReason,
                    c.NeedsReply,
                    c.ReplyStatusAr,
                    c.IsDelivered,
                    c.IsSettled,
                    c.SettledAtUtc,
                    c.OwnerDepartmentId,
                    OwnerDeptName = c.OwnerDepartment.NameAr,
                    ExtName = c.ExternalEntity != null ? c.ExternalEntity.NameAr : null,
                    IsRead = c.ReadReceipts.Any(r => r.UserId == userId),
                    AttCount = c.Attachments.Count(a => !a.IsDeleted),
                    IsDelegated = delEmpIds.Count > 0 && c.AssignedEmployeeId != empId && (
                        (c.AssignedEmployeeId.HasValue && delEmpIds.Contains(c.AssignedEmployeeId.Value)) ||
                        (c.CurrentHolderEmployeeId.HasValue && delEmpIds.Contains(c.CurrentHolderEmployeeId.Value)) ||
                        (c.CurrentHolderUserId.HasValue && delUserIds.Contains(c.CurrentHolderUserId.Value)) ||
                        delDeptIds.Contains(c.OwnerDepartmentId) ||
                        c.Routings.Any(r => r.Status != RoutingStatus.Completed && r.Status != RoutingStatus.Returned && r.Status != RoutingStatus.ArchivedCopy && ((r.ToEmployeeId.HasValue && delEmpIds.Contains(r.ToEmployeeId.Value)) || delDeptIds.Contains(r.ToDepartmentId)))),
                    RecipCount = c.Recipients.Count(rec => !rec.IsDeleted),
                    HolderUserId = c.CurrentHolderUserId,
                    HolderEmpId = c.CurrentHolderEmployeeId,
                    HolderDeptId = c.CurrentHolderDepartmentId,
                    c.WaitingMode,
                    c.WaitingBatchGroupId,
                    PendingWaitCount = c.WaitingBatchGroupId != null
                        ? c.Routings.Count(r => !r.IsDeleted && r.BatchGroupId == c.WaitingBatchGroupId && r.Status != RoutingStatus.Completed && r.Status != RoutingStatus.Returned && r.Status != RoutingStatus.ArchivedCopy)
                        : 0
                }),
            ct);

        var holderDeptNames = (await _exec.ToListAsync(
            _db.Query<Domain.Entities.Iam.Department>().Select(d => new { d.Id, d.NameAr }), ct))
            .ToDictionary(d => d.Id, d => d.NameAr);
        var holderUserNames = (await _exec.ToListAsync(
            _db.Query<Domain.Entities.Iam.User>().Select(u => new { u.Id, u.Employee.FullNameAr }), ct))
            .ToDictionary(u => u.Id, u => u.FullNameAr);
        var holderEmpNames = (await _exec.ToListAsync(
            _db.Query<Domain.Entities.Iam.Employee>().Select(e => new { e.Id, e.FullNameAr }), ct))
            .ToDictionary(e => e.Id, e => e.FullNameAr);

        var slaThresholds = await _exec.ToListAsync(
            _db.Query<Domain.Entities.Config.SlaPolicy>()
                .Where(p => p.IsActive)
                .Select(p => new { p.Priority, p.Direction, p.WarningThresholdPercent }),
            ct);

        var items = rows.Select(r =>
        {
            var policyWarn = slaThresholds
                .Where(p => p.Priority == r.Priority && (p.Direction == r.Direction || p.Direction == null))
                .OrderByDescending(p => p.Direction.HasValue)
                .Select(p => (int?)p.WarningThresholdPercent)
                .FirstOrDefault() ?? 75;

            var sla = WorkdayCalculator.EvaluateSla(
                serverUtcOffset,
                new DateTimeOffset(r.RegisteredAtUtc, TimeSpan.Zero),
                r.DueDateUtc.HasValue ? new DateTimeOffset(r.DueDateUtc.Value, TimeSpan.Zero) : null,
                policyWarn,
                r.IsSettled,
                r.SettledAtUtc.HasValue ? new DateTimeOffset(r.SettledAtUtc.Value, TimeSpan.Zero) : null,
                holidays);

            var hName = r.HolderUserId.HasValue
                ? holderUserNames.GetValueOrDefault(r.HolderUserId.Value)
                : r.HolderEmpId.HasValue ? holderEmpNames.GetValueOrDefault(r.HolderEmpId.Value) : null;
            var hDept = r.HolderDeptId.HasValue ? holderDeptNames.GetValueOrDefault(r.HolderDeptId.Value) : null;
            var canAct = r.Status is not (CorrespondenceStatus.Archived or CorrespondenceStatus.Closed)
                && !r.WaitingBatchGroupId.HasValue
                && (r.HolderUserId == userId
                    || (empId != Guid.Empty && r.HolderEmpId == empId)
                    || (r.HolderUserId.HasValue && delUserIds.Contains(r.HolderUserId.Value))
                    || (r.HolderEmpId.HasValue && delEmpIds.Contains(r.HolderEmpId.Value))
                    || (!r.HolderUserId.HasValue && !r.HolderEmpId.HasValue && r.HolderDeptId == deptId));

            return new CorrespondenceListItemDto(
                r.Id, r.RegistryNumber, r.HijriYear, r.Direction, r.ClassificationAr, r.SourceTypeAr,
                r.Subject, r.Status, r.Priority, r.SecrecyLevel,
                new DateTimeOffset(r.RegisteredAtUtc, TimeSpan.Zero), r.RegisteredHijriDate,
                r.DueDateUtc.HasValue ? new DateTimeOffset(r.DueDateUtc.Value, TimeSpan.Zero) : null, r.DueDateHijri,
                r.IsRoutingLocked, r.LockReason, r.NeedsReply, r.ReplyStatusAr, r.IsDelivered, r.IsSettled,
                r.OwnerDepartmentId, r.OwnerDeptName, r.ExtName,
                sla.State.ToString(), sla.RemainingWorkdays, r.IsRead, r.AttCount, r.IsDelegated, r.RecipCount,
                hName, hDept, r.WaitingMode, r.PendingWaitCount, canAct);
        }).ToList();

        return new PagedResult<CorrespondenceListItemDto>(items, page, pageSize, total);
    }

    public async Task<CorrespondenceDetailDto> Handle(GetCorrespondenceByIdQuery req, CancellationToken ct)
    {
        if (!await _visibility.CanAccessCorrespondenceAsync(req.Id, ct))
        {
            throw new NotFoundException(nameof(Correspondence), req.Id);
        }

        var userId = _currentUser.UserId;
        if (userId.HasValue)
        {
            var alreadyRead = await _exec.AnyAsync(
                _db.Query<CorrespondenceReadReceipt>().Where(r => r.CorrespondenceId == req.Id && r.UserId == userId.Value),
                ct);
            if (!alreadyRead)
            {
                try
                {
                    var (_, _, nowOffset, _) = await _hijriClock.GetCalendarContextAsync(ct);
                    _db.Add(new CorrespondenceReadReceipt(req.Id, userId.Value, nowOffset.UtcDateTime));
                    await _db.SaveChangesAsync(ct);
                }
                catch
                {
                    // M2-B06: Concurrent read from same user may collide on unique (CorrespondenceId, UserId)
                }
            }
        }

        return await BuildDetailAsync(req.Id, ct);
    }

    public Task<Unit> Handle(UpdateCorrespondenceCommand req, CancellationToken ct)
    {
        throw new DomainRuleException(
            "BR-META-IMMUTABLE",
            "لا يمكن تعديل بيانات المعاملة الأساسية بعد حفظها. يمكنك إضافة ملاحظة أو مرفق أو رد فقط إن كانت المعاملة في مسؤوليتك.");
    }

    public async Task<Unit> Handle(LockRoutingCommand req, CancellationToken ct)
    {
        var corr = await GetAccessibleTrackedAsync(req.Id, ct);
        if (corr.Status is CorrespondenceStatus.Archived or CorrespondenceStatus.Closed)
        {
            throw new DomainRuleException("BR-ARCHIVED-LOCK", "لا يمكن قفل معاملة مؤرشفة أو مغلقة.");
        }

        var (_, todayHijri, nowOffset, _) = await _hijriClock.GetCalendarContextAsync(ct);
        await _custody.EnsureCallerIsHolderOrDelegateAsync(corr, nowOffset.UtcDateTime, ct);
        var actorId = _currentUser.UserId ?? Guid.Empty;

        corr.LockRouting(req.ReasonAr, nowOffset.UtcDateTime, actorId);
        _db.Add(new CorrespondenceHistoryEntry(corr.Id, nowOffset.UtcDateTime, todayHijri, actorId, _currentUser.Username ?? "موظف", "Lock", $"تم قفل الإحالة: {req.ReasonAr}"));
        await _db.SaveChangesAsync(ct);
        return Unit.Value;
    }

    public async Task<Unit> Handle(UnlockRoutingCommand req, CancellationToken ct)
    {
        var corr = await GetAccessibleTrackedAsync(req.Id, ct);
        if (corr.Status is CorrespondenceStatus.Archived or CorrespondenceStatus.Closed)
        {
            throw new DomainRuleException("BR-ARCHIVED-LOCK", "لا يمكن فتح قفل معاملة مؤرشفة أو مغلقة.");
        }

        var (_, todayHijri, nowOffset, _) = await _hijriClock.GetCalendarContextAsync(ct);
        await _custody.EnsureCallerIsHolderOrDelegateAsync(corr, nowOffset.UtcDateTime, ct);
        var actorId = _currentUser.UserId ?? Guid.Empty;

        corr.UnlockRouting(nowOffset.UtcDateTime, actorId);
        var unlockDesc = string.IsNullOrWhiteSpace(req.ReasonAr)
            ? "تم فتح قفل الإحالة"
            : $"تم فتح قفل الإحالة — السبب: {req.ReasonAr.Trim()}";
        _db.Add(new CorrespondenceHistoryEntry(corr.Id, nowOffset.UtcDateTime, todayHijri, actorId, _currentUser.Username ?? "موظف", "Unlock", unlockDesc));
        await _db.SaveChangesAsync(ct);
        return Unit.Value;
    }

    public async Task<DateTimeOffset> Handle(ExtendDueDateCommand req, CancellationToken ct)
    {
        var corr = await GetAccessibleTrackedAsync(req.Id, ct);
        if (corr.Status is CorrespondenceStatus.Archived or CorrespondenceStatus.Closed)
        {
            throw new DomainRuleException("BR-ARCHIVED-LOCK", "لا يمكن تعديل مهلة معاملة مؤرشفة أو مغلقة.");
        }
        if (corr.IsSettled)
        {
            throw new DomainRuleException("BR-SETTLED-LOCK", "لا يمكن تمديد مهلة معاملة مسددة.");
        }

        var (_, todayHijri, nowOffset, holidays) = await _hijriClock.GetCalendarContextAsync(ct);
        await _custody.EnsureCallerIsHolderOrDelegateAsync(corr, nowOffset.UtcDateTime, ct);
        var actorId = _currentUser.UserId ?? Guid.Empty;

        var baseOffset = corr.DueDateUtc.HasValue && corr.DueDateUtc.Value > nowOffset.UtcDateTime
            ? new DateTimeOffset(corr.DueDateUtc.Value, TimeSpan.Zero)
            : nowOffset;

        var newDue = WorkdayCalculator.ComputeDueDateUtc(baseOffset, req.AdditionalWorkdays, holidays);
        var newDueHijri = await _hijriClock.ToHijriIsoAsync(newDue, ct);

        corr.ExtendOrModifyDueDate(newDue.UtcDateTime, newDueHijri, req.ReasonAr, nowOffset.UtcDateTime, actorId);
        _db.Add(new CorrespondenceHistoryEntry(corr.Id, nowOffset.UtcDateTime, todayHijri, actorId, _currentUser.Username ?? "موظف", "ExtendDueDate", $"تعديل تاريخ الاستحقاق إلى {newDueHijri} — السبب: {req.ReasonAr}"));
        await _db.SaveChangesAsync(ct);
        return newDue;
    }

    public async Task<Unit> Handle(MarkDeliveredCommand req, CancellationToken ct)
    {
        var corr = await GetAccessibleTrackedAsync(req.Id, ct);
        if (corr.Status is CorrespondenceStatus.Archived or CorrespondenceStatus.Closed)
        {
            throw new DomainRuleException("BR-ARCHIVED-LOCK", "لا يمكن تسجيل تسليم لمعاملة مؤرشفة أو مغلقة.");
        }

        var (_, todayHijri, nowOffset, _) = await _hijriClock.GetCalendarContextAsync(ct);
        await _custody.EnsureCallerIsHolderOrDelegateAsync(corr, nowOffset.UtcDateTime, ct);
        var actorId = _currentUser.UserId ?? Guid.Empty;

        corr.MarkDelivered(nowOffset.UtcDateTime, actorId);
        _db.Add(new CorrespondenceHistoryEntry(corr.Id, nowOffset.UtcDateTime, todayHijri, actorId, _currentUser.Username ?? "موظف", "Delivered", "تم تسليم الخطاب وإثبات الاستلام"));
        await _db.SaveChangesAsync(ct);
        return Unit.Value;
    }

    public async Task<Unit> Handle(MarkRecipientDeliveredCommand req, CancellationToken ct)
    {
        var corr = await GetAccessibleTrackedAsync(req.CorrespondenceId, ct);
        if (corr.Status is CorrespondenceStatus.Archived or CorrespondenceStatus.Closed)
        {
            throw new DomainRuleException("BR-ARCHIVED-LOCK", "لا يمكن توثيق تسليم مستلم لمعاملة مؤرشفة أو مغلقة.");
        }

        var recipient = await _exec.FirstOrDefaultAsync(
            _db.Track<CorrespondenceRecipient>().Where(r => r.Id == req.RecipientId && r.CorrespondenceId == req.CorrespondenceId),
            ct) ?? throw new NotFoundException(nameof(CorrespondenceRecipient), req.RecipientId);

        var (_, todayHijri, nowOffset, _) = await _hijriClock.GetCalendarContextAsync(ct);
        await _custody.EnsureCallerIsHolderOrDelegateAsync(corr, nowOffset.UtcDateTime, ct);
        var actorId = _currentUser.UserId ?? Guid.Empty;
        recipient.MarkDelivered(req.RecipientName, req.ReceiptCode, nowOffset.UtcDateTime, actorId);
        if (recipient.RecipientRole == RecipientRole.PrimaryOriginal && !corr.IsDelivered)
        {
            corr.MarkDelivered(nowOffset.UtcDateTime, actorId);
        }

        _db.Add(new CorrespondenceHistoryEntry(
            corr.Id,
            nowOffset.UtcDateTime,
            todayHijri,
            actorId,
            _currentUser.Username ?? "موظف",
            "RecipientDelivered",
            $"تم توثيق تسليم {(recipient.RecipientRole == RecipientRole.PrimaryOriginal ? "الأصل" : "صورة")}{(string.IsNullOrWhiteSpace(req.RecipientName) ? "" : $" إلى {req.RecipientName}")}"));

        await _db.SaveChangesAsync(ct);
        return Unit.Value;
    }

    public async Task<Unit> Handle(SettleCorrespondenceCommand req, CancellationToken ct)
    {
        var corr = await GetAccessibleTrackedAsync(req.Id, ct);
        if (corr.IsRoutingLocked)
        {
            throw new DomainRuleException("BR-LOCKED", "المعاملة مقفلة حالياً ولا يمكن تسديدها.");
        }
        if (corr.Status is CorrespondenceStatus.Archived or CorrespondenceStatus.Closed)
        {
            throw new DomainRuleException("BR-ARCHIVED-LOCK", "لا يمكن تسديد معاملة مؤرشفة أو مغلقة.");
        }

        var (_, todayHijri, nowOffset, _) = await _hijriClock.GetCalendarContextAsync(ct);
        await _custody.EnsureCallerIsHolderOrDelegateAsync(corr, nowOffset.UtcDateTime, ct);
        var actorId = _currentUser.UserId ?? Guid.Empty;

        corr.Settle(req.RelatedCorrespondenceId, req.SettlementNote, nowOffset.UtcDateTime, actorId);

        if (req.RelatedCorrespondenceId.HasValue)
        {
            if (!await _visibility.CanAccessCorrespondenceAsync(req.RelatedCorrespondenceId.Value, ct))
            {
                throw new NotFoundException(nameof(Correspondence), req.RelatedCorrespondenceId.Value);
            }

            var linkExists = await _exec.AnyAsync(
                _db.Query<CorrespondenceLink>().Where(l =>
                    l.SourceCorrespondenceId == corr.Id && l.TargetCorrespondenceId == req.RelatedCorrespondenceId.Value),
                ct);
            if (!linkExists)
            {
                _db.Add(new CorrespondenceLink(corr.Id, req.RelatedCorrespondenceId.Value, "تسديد وربط ثنائي", req.SettlementNote, nowOffset.UtcDateTime, actorId));
            }
        }

        _db.Add(new CorrespondenceHistoryEntry(corr.Id, nowOffset.UtcDateTime, todayHijri, actorId, _currentUser.Username ?? "موظف", "Settle", $"تم تسديد المعاملة: {req.SettlementNote}"));
        await _db.SaveChangesAsync(ct);
        return Unit.Value;
    }

    public async Task<CorrespondenceNoteDto> Handle(AddCorrespondenceNoteCommand req, CancellationToken ct)
    {
        var corr = await GetAccessibleTrackedAsync(req.Id, ct);
        if (req.IsOfficialDecision &&
            !string.Equals(_currentUser.RoleCode, RoleCodes.ExecutiveLeadership, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(_currentUser.RoleCode, RoleCodes.DepartmentManager, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(_currentUser.RoleCode, RoleCodes.ItSystemAdmin, StringComparison.OrdinalIgnoreCase))
        {
            throw new ForbiddenAccessException("BR-NOTE-DECISION", "تسجيل قرار رسمي متاح فقط للقيادة العليا أو مدير الإدارة.");
        }

        var (_, todayHijri, nowOffset, _) = await _hijriClock.GetCalendarContextAsync(ct);
        await _custody.EnsureCallerIsHolderOrDelegateAsync(corr, nowOffset.UtcDateTime, ct);
        var actorId = _currentUser.UserId ?? Guid.Empty;
        var deptId = _currentUser.DepartmentId ?? corr.OwnerDepartmentId;

        var note = new CorrespondenceNote(corr.Id, actorId, deptId, req.NoteText, req.IsConfidential, req.IsOfficialDecision, nowOffset.UtcDateTime);
        _db.Add(note);
        _db.Add(new CorrespondenceHistoryEntry(corr.Id, nowOffset.UtcDateTime, todayHijri, actorId, _currentUser.Username ?? "موظف", "Note", req.IsConfidential ? "إضافة ملاحظة سرية" : "إضافة شرح / ملاحظة رسمية"));
        await _db.SaveChangesAsync(ct);

        return new CorrespondenceNoteDto(note.Id, note.AuthorUserId, note.AuthorDepartmentId, note.NoteText, note.IsConfidential, note.IsOfficialDecision, note.CreatedAtUtc);
    }

    public async Task<Unit> Handle(SoftDeleteCorrespondenceCommand req, CancellationToken ct)
    {
        var corr = await GetAccessibleTrackedAsync(req.Id, ct);
        if (corr.Status is CorrespondenceStatus.Archived or CorrespondenceStatus.Closed)
        {
            throw new DomainRuleException("BR-ARCHIVED-LOCK", "لا يمكن حذف معاملة مؤرشفة أو مغلقة.");
        }
        if (corr.IsRoutingLocked)
        {
            throw new DomainRuleException("BR-LOCKED", "لا يمكن حذف معاملة مقفلة للمراجعة.");
        }
        var hasValidSig = await _exec.AnyAsync(
            _db.Query<DigitalSignature>().Where(s => s.CorrespondenceId == corr.Id && s.Status == DigitalSignatureStatus.Valid), ct);
        if (hasValidSig)
        {
            throw new DomainRuleException("BR-SIGN-LOCK", "لا يمكن حذف معاملة مختومة بتوقيع إلكتروني سارٍ؛ يلزم إبطال التوقيع أولاً.");
        }

        var (_, todayHijri, nowOffset, _) = await _hijriClock.GetCalendarContextAsync(ct);
        await _custody.EnsureCallerIsHolderOrDelegateAsync(corr, nowOffset.UtcDateTime, ct);
        var actorId = _currentUser.UserId ?? Guid.Empty;

        corr.SoftDelete(nowOffset.UtcDateTime, actorId);
        _db.Add(new CorrespondenceHistoryEntry(corr.Id, nowOffset.UtcDateTime, todayHijri, actorId, _currentUser.Username ?? "موظف", "SoftDelete", "تم حذف المعاملة منطقياً"));
        await _db.SaveChangesAsync(ct);
        return Unit.Value;
    }

    public async Task<Unit> Handle(ArchiveElectronicCommand req, CancellationToken ct)
    {
        var corr = await GetAccessibleTrackedAsync(req.Id, ct);
        var (_, todayHijri, nowOffset, _) = await _hijriClock.GetCalendarContextAsync(ct);
        var utcNow = nowOffset.UtcDateTime;
        var onBehalfOf = await _custody.EnsureCallerIsHolderOrDelegateAsync(corr, utcNow, ct);
        var actorId = _currentUser.UserId ?? Guid.Empty;

        if (corr.CurrentHolderRoutingId.HasValue)
        {
            var activeHop = await _exec.FirstOrDefaultAsync(
                _db.Track<CorrespondenceRouting>().Where(r => r.Id == corr.CurrentHolderRoutingId.Value), ct);
            if (activeHop is not null && activeHop.Status is not (RoutingStatus.Completed or RoutingStatus.Returned or RoutingStatus.ArchivedCopy))
            {
                activeHop.Complete(utcNow, actorId);
            }
        }

        corr.ArchiveElectronically(utcNow, actorId);

        var actorName = await _custody.GetUserDisplayNameAsync(actorId, ct) ?? _currentUser.Username ?? "موظف";
        var onBehalfName = onBehalfOf.HasValue ? await _custody.GetUserDisplayNameAsync(onBehalfOf, ct) : null;
        var suffix = !string.IsNullOrWhiteSpace(onBehalfName) ? $" (بالإنابة عن {onBehalfName})" : string.Empty;

        _db.Add(new CorrespondenceHistoryEntry(
            corr.Id, utcNow, todayHijri, actorId, $"{actorName}{suffix}",
            "Archive", $"تمت الأرشفة الإلكترونية وإنهاء المعاملة من {actorName}{suffix}"));
        await _db.SaveChangesAsync(ct);
        return Unit.Value;
    }

    public async Task<CorrespondenceTimelineDto> Handle(GetCorrespondenceTimelineQuery req, CancellationToken ct)
    {
        if (!await _visibility.CanAccessCorrespondenceAsync(req.Id, ct))
        {
            throw new NotFoundException(nameof(Correspondence), req.Id);
        }

        var viewerId = _currentUser.UserId ?? Guid.Empty;
        var viewerEmpId = _currentUser.EmployeeId ?? Guid.Empty;
        var viewerDeptId = _currentUser.DepartmentId ?? Guid.Empty;
        var viewerSecId = _currentUser.SectionId ?? Guid.Empty;
        var viewerRole = _currentUser.RoleCode;
        var (_, _, nowOffset, _) = await _hijriClock.GetCalendarContextAsync(ct);
        var nowUtc = nowOffset.UtcDateTime;

        var corr = await _exec.FirstOrDefaultAsync(
            _db.Query<Correspondence>().Where(c => c.Id == req.Id), ct)
            ?? throw new NotFoundException(nameof(Correspondence), req.Id);

        var canViewFull = await _custody.CanUserViewFullTimelineAsync(corr.Id, viewerId, ct);

        var deptNames = (await _exec.ToListAsync(
            _db.Query<Domain.Entities.Iam.Department>().Select(d => new { d.Id, d.NameAr }), ct))
            .ToDictionary(d => d.Id, d => d.NameAr);

        var secNames = (await _exec.ToListAsync(
            _db.Query<Domain.Entities.Iam.Section>().Select(s => new { s.Id, s.NameAr }), ct))
            .ToDictionary(s => s.Id, s => s.NameAr);

        var userNames = (await _exec.ToListAsync(
            _db.Query<Domain.Entities.Iam.User>().Select(u => new { u.Id, u.Employee.FullNameAr }), ct))
            .ToDictionary(u => u.Id, u => u.FullNameAr);

        var empNames = (await _exec.ToListAsync(
            _db.Query<Domain.Entities.Iam.Employee>().Select(e => new { e.Id, e.FullNameAr }), ct))
            .ToDictionary(e => e.Id, e => e.FullNameAr);

        var rawRoutings = await _exec.ToListAsync(
            _db.Query<CorrespondenceRouting>()
                .Where(r => r.CorrespondenceId == corr.Id)
                .OrderBy(r => r.SequenceOrder), ct);

        var depthMap = new Dictionary<Guid, int>();
        foreach (var r in rawRoutings)
        {
            if (r.ParentRoutingId.HasValue && depthMap.TryGetValue(r.ParentRoutingId.Value, out var parentDepth))
                depthMap[r.Id] = Math.Min(4, parentDepth + 1);
            else
                depthMap[r.Id] = 0;
        }

        // If viewer is a SharedForInfo-only recipient without tracking grant, show only their own copy
        var visibleRoutings = canViewFull
            ? rawRoutings
            : rawRoutings.Where(r =>
                r.FromUserId == viewerId ||
                r.ToEmployeeId == viewerEmpId ||
                (!r.ToEmployeeId.HasValue && r.ToSectionId == viewerSecId && r.ToDepartmentId == viewerDeptId) ||
                (!r.ToEmployeeId.HasValue && !r.ToSectionId.HasValue && r.ToDepartmentId == viewerDeptId)).ToList();

        static string GetStatusLabel(CorrespondenceRouting r, bool isOverdue)
        {
            if (r.Status == RoutingStatus.ArchivedCopy) return "تمت أرشفة النسخة";
            if (r.Status == RoutingStatus.Returned) return "مُرجعة إلى المُحيل";
            if (r.Status == RoutingStatus.Completed) return r.RepliedAtUtc.HasValue ? "تم الرد" : "تم التسليم والتحويل";
            if (isOverdue) return r.RoutingMode == RoutingMode.SharedNeedsReply ? "متأخرة عن الرد" : r.RoutingMode == RoutingMode.SharedForInfo ? "متأخرة عن أرشفة الاطلاع" : "متأخرة عن الإجراء";
            if (r.Status == RoutingStatus.PendingReceipt) return "بانتظار الاستلام";
            if (r.RoutingMode is RoutingMode.SharedNeedsReply or RoutingMode.InternalAssignment) return "بانتظار الرد";
            if (r.RoutingMode == RoutingMode.SharedForInfo) return "للاطلاع (بانتظار الأرشفة)";
            return "مستلمة — قيد المعالجة";
        }

        var steps = visibleRoutings.Select(r =>
        {
            var isOpen = r.Status is not (RoutingStatus.Completed or RoutingStatus.Returned or RoutingStatus.ArchivedCopy);
            var isOverdue = isOpen && r.StepDueDateUtc.HasValue && r.StepDueDateUtc.Value < nowUtc;
            return new TimelineStepDto(
                r.Id,
                r.SequenceOrder,
                r.ParentRoutingId,
                r.BatchGroupId,
                r.RoutingMode,
                RoutingWorkflowPolicy.GetRoutingModeLabelAr(r.RoutingMode),
                r.Status,
                GetStatusLabel(r, isOverdue),
                userNames.GetValueOrDefault(r.FromUserId, "موظف"),
                deptNames.GetValueOrDefault(r.FromDepartmentId, ""),
                r.ToEmployeeId.HasValue ? empNames.GetValueOrDefault(r.ToEmployeeId.Value, "") : deptNames.GetValueOrDefault(r.ToDepartmentId, ""),
                deptNames.GetValueOrDefault(r.ToDepartmentId, ""),
                r.ToSectionId.HasValue ? secNames.GetValueOrDefault(r.ToSectionId.Value) : null,
                r.ActedOnBehalfOfUserId.HasValue ? userNames.GetValueOrDefault(r.ActedOnBehalfOfUserId.Value) : null,
                r.InstructionText,
                new DateTimeOffset(r.SentAtUtc, TimeSpan.Zero),
                r.SentHijriDate,
                r.ReceivedAtUtc.HasValue ? new DateTimeOffset(r.ReceivedAtUtc.Value, TimeSpan.Zero) : null,
                r.ReceivedByUserId.HasValue ? userNames.GetValueOrDefault(r.ReceivedByUserId.Value) : null,
                r.StepDueDateUtc.HasValue ? new DateTimeOffset(r.StepDueDateUtc.Value, TimeSpan.Zero) : null,
                isOverdue,
                r.RepliedAtUtc.HasValue ? new DateTimeOffset(r.RepliedAtUtc.Value, TimeSpan.Zero) : null,
                r.RepliedByUserId.HasValue ? userNames.GetValueOrDefault(r.RepliedByUserId.Value) : null,
                r.ReplyText,
                r.ReturnReason,
                r.ArchivedCopyAtUtc.HasValue ? new DateTimeOffset(r.ArchivedCopyAtUtc.Value, TimeSpan.Zero) : null,
                r.ArchivedCopyByUserId.HasValue ? userNames.GetValueOrDefault(r.ArchivedCopyByUserId.Value) : null,
                depthMap.GetValueOrDefault(r.Id, 0));
        }).ToList();

        var isArchived = corr.Status is CorrespondenceStatus.Archived or CorrespondenceStatus.Closed;
        var pendingReplies = corr.WaitingBatchGroupId.HasValue && corr.WaitingMode is RoutingMode.SharedNeedsReply or RoutingMode.InternalAssignment
            ? rawRoutings.Count(r => r.BatchGroupId == corr.WaitingBatchGroupId && r.Status is not (RoutingStatus.Completed or RoutingStatus.Returned))
            : 0;
        var pendingInfo = corr.WaitingBatchGroupId.HasValue && corr.WaitingMode == RoutingMode.SharedForInfo
            ? rawRoutings.Count(r => r.BatchGroupId == corr.WaitingBatchGroupId && r.Status != RoutingStatus.ArchivedCopy)
            : 0;

        var holderName = corr.CurrentHolderUserId.HasValue
            ? userNames.GetValueOrDefault(corr.CurrentHolderUserId.Value)
            : corr.CurrentHolderEmployeeId.HasValue
                ? empNames.GetValueOrDefault(corr.CurrentHolderEmployeeId.Value)
                : null;
        var holderDeptName = corr.CurrentHolderDepartmentId.HasValue
            ? deptNames.GetValueOrDefault(corr.CurrentHolderDepartmentId.Value)
            : null;

        string summaryAr;
        if (isArchived)
            summaryAr = "المعاملة مؤرشفة ومنتهية.";
        else if (corr.WaitingMode == RoutingMode.SharedNeedsReply)
            summaryAr = $"بانتظار ردود ({pendingReplies}) جهة/جهات — لا يملك المُحيل أي إجراء حتى تكتمل.";
        else if (corr.WaitingMode == RoutingMode.SharedForInfo)
            summaryAr = $"مشتركة للاطلاع — بانتظار أرشفة ({pendingInfo}) نسخة/نسخ لتنتهي تلقائياً.";
        else if (corr.WaitingMode == RoutingMode.InternalAssignment)
            summaryAr = "بانتظار رد الموظف المكلَّف داخل الجهة.";
        else if (!string.IsNullOrWhiteSpace(holderName))
            summaryAr = $"في مسؤولية: {holderName} ({holderDeptName})";
        else
            summaryAr = $"في مسؤولية: {holderDeptName ?? "غير محددة"}";

        var canActAsHolder = false;
        if (!isArchived && !corr.WaitingBatchGroupId.HasValue)
        {
            try
            {
                await _custody.EnsureCallerIsHolderOrDelegateAsync(corr, nowUtc, ct);
                canActAsHolder = true;
            }
            catch { }
        }

        // Active routing row addressed to caller (or their delegator)
        var activeDelegations = await _exec.ToListAsync(
            _db.Query<AuthorityDelegation>()
                .Where(d => d.DelegateUserId == viewerId && !d.IsCancelled && d.IncludesRoutingReply && d.StartDateUtc <= nowUtc && d.EndDateUtc >= nowUtc)
                .Select(d => d.DelegatorUserId), ct);
        var delEmpIds = activeDelegations.Count == 0
            ? new HashSet<Guid>()
            : (await _exec.ToListAsync(
                _db.Query<Domain.Entities.Iam.User>()
                    .Where(u => activeDelegations.Contains(u.Id) && u.IsActive && !u.IsDeleted)
                    .Select(u => u.EmployeeId), ct)).ToHashSet();

        var activeForCaller = rawRoutings
            .Where(r => r.Status is not (RoutingStatus.Completed or RoutingStatus.Returned or RoutingStatus.ArchivedCopy) && (
                (viewerEmpId != Guid.Empty && r.ToEmployeeId == viewerEmpId) ||
                (r.ToEmployeeId.HasValue && delEmpIds.Contains(r.ToEmployeeId.Value)) ||
                (!r.ToEmployeeId.HasValue && r.ToSectionId == viewerSecId && r.ToDepartmentId == viewerDeptId) ||
                (!r.ToEmployeeId.HasValue && !r.ToSectionId.HasValue && r.ToDepartmentId == viewerDeptId)))
            .OrderByDescending(r => r.SequenceOrder)
            .FirstOrDefault();

        var canReply = activeForCaller is not null && activeForCaller.RoutingMode is RoutingMode.SharedNeedsReply or RoutingMode.InternalAssignment;
        var canArchiveInfo = activeForCaller is not null && activeForCaller.RoutingMode == RoutingMode.SharedForInfo;
        var canReturn = (canActAsHolder && corr.CurrentHolderRoutingId.HasValue && rawRoutings.Any(r => r.Id == corr.CurrentHolderRoutingId.Value))
            || canReply;
        var canAssignInternally = (canActAsHolder || (activeForCaller?.RoutingMode == RoutingMode.SharedNeedsReply)) &&
            await _custody.CanUserAssignInternallyAsync(viewerId, viewerDeptId, viewerRole, ct);

        var overallOverdue = !isArchived && (
            steps.Any(s => s.IsOverdue) ||
            (corr.DueDateUtc.HasValue && corr.DueDateUtc.Value < nowUtc));

        return new CorrespondenceTimelineDto(
            corr.Id, corr.RegistryNumber, corr.Subject, corr.Status, summaryAr,
            holderName, holderDeptName,
            corr.WaitingMode is RoutingMode.SharedNeedsReply or RoutingMode.InternalAssignment, pendingReplies,
            corr.WaitingMode == RoutingMode.SharedForInfo, pendingInfo,
            isArchived, overallOverdue, canViewFull,
            canActAsHolder, canReturn, canReply, canActAsHolder, canArchiveInfo, canAssignInternally,
            activeForCaller?.Id ?? corr.CurrentHolderRoutingId,
            activeForCaller?.RoutingMode,
            steps);
    }

    private async Task<Correspondence> GetAccessibleTrackedAsync(Guid id, CancellationToken ct)
    {
        if (!await _visibility.CanAccessCorrespondenceAsync(id, ct))
        {
            throw new NotFoundException(nameof(Correspondence), id);
        }

        return await _exec.FirstOrDefaultAsync(_db.Track<Correspondence>().Where(c => c.Id == id), ct)
            ?? throw new NotFoundException(nameof(Correspondence), id);
    }

    private async Task<CorrespondenceDetailDto> BuildDetailAsync(Guid id, CancellationToken ct)
    {
        var c = await _exec.FirstOrDefaultAsync(
            _db.Query<Correspondence>().Where(x => x.Id == id).Select(x => new
            {
                x.Id, x.RegistryNumber, x.SequenceNumber, x.HijriYear, x.Direction,
                x.ClassificationAr, x.SourceTypeAr, x.Subject, x.SummaryAr, x.SearchTags,
                x.ExternalEntityId,
                ExtName = x.ExternalEntity != null ? x.ExternalEntity.NameAr : null,
                x.ExternalReferenceNumber, x.ExternalDocumentDate,
                x.RegisteredAtUtc, x.RegisteredHijriDate,
                x.Status, x.Priority, x.SecrecyLevel,
                x.OwnerDepartmentId, DeptName = x.OwnerDepartment.NameAr,
                x.OwnerSectionId, SecName = x.OwnerSection != null ? x.OwnerSection.NameAr : null,
                x.AssignedEmployeeId, EmpName = x.AssignedEmployee != null ? x.AssignedEmployee.FullNameAr : null,
                x.DueDateUtc, x.DueDateHijri, x.DueDateLastChangeReason, x.DueDateChangeCount,
                x.IsRoutingLocked, x.LockReason, x.NeedsReply, x.ReplyStatusAr,
                x.IsDelivered, x.DeliveredAtUtc, x.IsSettled, x.SettledAtUtc,
                x.SettlementNote, x.RelatedCorrespondenceId, x.SignedQrPayload,
                x.CurrentHolderDepartmentId, x.CurrentHolderEmployeeId, x.CurrentHolderUserId, x.CurrentHolderRoutingId,
                x.WaitingBatchGroupId, x.WaitingMode
            }), ct) ?? throw new NotFoundException(nameof(Correspondence), id);

        var deptNames = (await _exec.ToListAsync(
            _db.Query<Domain.Entities.Iam.Department>().Select(d => new { d.Id, d.NameAr }), ct))
            .ToDictionary(d => d.Id, d => d.NameAr);

        var userNames = (await _exec.ToListAsync(
            _db.Query<Domain.Entities.Iam.User>().Select(u => new { u.Id, u.Employee.FullNameAr }), ct))
            .ToDictionary(u => u.Id, u => u.FullNameAr);

        var empNames = (await _exec.ToListAsync(
            _db.Query<Domain.Entities.Iam.Employee>().Select(e => new { e.Id, e.FullNameAr }), ct))
            .ToDictionary(e => e.Id, e => e.FullNameAr);

        var (_, _, nowOffset, holidays) = await _hijriClock.GetCalendarContextAsync(ct);
        var nowUtc = nowOffset.UtcDateTime;

        var rawRoutings = await _exec.ToListAsync(
            _db.Query<CorrespondenceRouting>()
                .Where(r => r.CorrespondenceId == id)
                .OrderBy(r => r.SequenceOrder)
                .Select(r => new
                {
                    r.Id, r.SequenceOrder, r.FromUserId, r.FromDepartmentId,
                    r.ToDepartmentId, ToDeptName = r.ToDepartment.NameAr,
                    r.ToSectionId, SecName = r.ToSection != null ? r.ToSection.NameAr : null,
                    r.ToEmployeeId, EmpName = r.ToEmployee != null ? r.ToEmployee.FullNameAr : null,
                    r.IsPrimary, r.ActionType, r.InstructionText, r.Status,
                    r.SentAtUtc, r.SentHijriDate,
                    r.ReceivedAtUtc, r.ReceivedByUserId, r.ActedOnBehalfOfUserId,
                    r.RepliedAtUtc, r.ReplyText, r.ReturnReason, r.ArchivedCopyAtUtc,
                    r.CompletedAtUtc, r.StepDueDateUtc, r.EscalationLevel,
                    r.RoutingMode, r.ParentRoutingId, r.BatchGroupId
                }),
            ct);

        var routings = rawRoutings.Select(r =>
        {
            var isOpen = r.Status is not (RoutingStatus.Completed or RoutingStatus.Returned or RoutingStatus.ArchivedCopy);
            var isOverdue = isOpen && r.StepDueDateUtc.HasValue && r.StepDueDateUtc.Value < nowUtc;
            return new CorrespondenceRoutingDto(
                r.Id, r.SequenceOrder, r.FromDepartmentId,
                deptNames.GetValueOrDefault(r.FromDepartmentId, ""),
                r.ToDepartmentId, r.ToDeptName,
                r.ToSectionId, r.SecName,
                r.ToEmployeeId, r.EmpName,
                r.IsPrimary, r.ActionType, r.InstructionText, r.Status,
                new DateTimeOffset(r.SentAtUtc, TimeSpan.Zero), r.SentHijriDate,
                r.ReceivedAtUtc.HasValue ? new DateTimeOffset(r.ReceivedAtUtc.Value, TimeSpan.Zero) : null,
                r.CompletedAtUtc.HasValue ? new DateTimeOffset(r.CompletedAtUtc.Value, TimeSpan.Zero) : null,
                r.StepDueDateUtc.HasValue ? new DateTimeOffset(r.StepDueDateUtc.Value, TimeSpan.Zero) : null,
                r.EscalationLevel,
                r.RoutingMode, r.ParentRoutingId, r.BatchGroupId,
                userNames.GetValueOrDefault(r.FromUserId),
                r.ReceivedByUserId.HasValue ? userNames.GetValueOrDefault(r.ReceivedByUserId.Value) : null,
                r.ActedOnBehalfOfUserId.HasValue ? userNames.GetValueOrDefault(r.ActedOnBehalfOfUserId.Value) : null,
                r.RepliedAtUtc.HasValue ? new DateTimeOffset(r.RepliedAtUtc.Value, TimeSpan.Zero) : null,
                r.ReplyText,
                r.ReturnReason,
                r.ArchivedCopyAtUtc.HasValue ? new DateTimeOffset(r.ArchivedCopyAtUtc.Value, TimeSpan.Zero) : null,
                isOverdue);
        }).ToList();

        var viewerId = _currentUser.UserId ?? Guid.Empty;
        var isExecViewer = string.Equals(_currentUser.RoleCode, RoleCodes.ExecutiveLeadership, StringComparison.OrdinalIgnoreCase)
            || string.Equals(_currentUser.RoleCode, RoleCodes.ItSystemAdmin, StringComparison.OrdinalIgnoreCase);

        var notes = await _exec.ToListAsync(
            _db.Query<CorrespondenceNote>()
                .Where(n => n.CorrespondenceId == id && (
                    (!n.IsConfidential && !n.IsManagerNotification) ||
                    n.AuthorUserId == viewerId ||
                    n.TargetUserId == viewerId ||
                    (!n.IsManagerNotification && isExecViewer)))
                .OrderByDescending(n => n.CreatedAtUtc)
                .Select(n => new CorrespondenceNoteDto(n.Id, n.AuthorUserId, n.AuthorDepartmentId, n.NoteText, n.IsConfidential, n.IsOfficialDecision, n.CreatedAtUtc)),
            ct);

        var attachments = await _exec.ToListAsync(
            _db.Query<Domain.Entities.Dms.Attachment>()
                .Where(a => a.CorrespondenceId == id)
                .OrderByDescending(a => a.UploadedAtUtc)
                .Select(a => new CorrespondenceAttachmentDto(a.Id, a.OriginalFileName, a.MimeType, a.SizeBytes, a.Sha256Hash, a.PageCount, a.ScanMode, a.IsPrimaryDocument, new DateTimeOffset(a.UploadedAtUtc, TimeSpan.Zero), a.VersionNumber, a.IsSignedImmutable)),
            ct);

        var history = await _exec.ToListAsync(
            _db.Query<CorrespondenceHistoryEntry>()
                .Where(h => h.CorrespondenceId == id)
                .OrderByDescending(h => h.OccurredAtUtc)
                .Select(h => new CorrespondenceHistoryDto(h.Id, new DateTimeOffset(h.OccurredAtUtc, TimeSpan.Zero), h.OccurredHijriDate, h.ActorNameAr, h.EventType, h.DescriptionAr)),
            ct);

        var recipients = await _exec.ToListAsync(
            _db.Query<CorrespondenceRecipient>()
                .Where(r => r.CorrespondenceId == id)
                .OrderBy(r => r.RecipientRole)
                .Select(r => new CorrespondenceRecipientDto(
                    r.Id,
                    r.ExternalEntityId,
                    r.ExternalEntity.NameAr,
                    r.RecipientRole,
                    r.IsDelivered,
                    r.DeliveredAtUtc.HasValue ? new DateTimeOffset(r.DeliveredAtUtc.Value, TimeSpan.Zero) : null,
                    r.DeliveryRecipientName,
                    r.DeliveryReceiptCode)),
            ct);

        var detailWarnPolicy = await _exec.FirstOrDefaultAsync(
            _db.Query<Domain.Entities.Config.SlaPolicy>()
                .Where(p => p.IsActive && p.Priority == c.Priority && (p.Direction == c.Direction || p.Direction == null))
                .OrderByDescending(p => p.Direction.HasValue),
            ct);

        var sla = WorkdayCalculator.EvaluateSla(
            nowOffset,
            new DateTimeOffset(c.RegisteredAtUtc, TimeSpan.Zero),
            c.DueDateUtc.HasValue ? new DateTimeOffset(c.DueDateUtc.Value, TimeSpan.Zero) : null,
            detailWarnPolicy?.WarningThresholdPercent ?? 75,
            c.IsSettled,
            c.SettledAtUtc.HasValue ? new DateTimeOffset(c.SettledAtUtc.Value, TimeSpan.Zero) : null,
            holidays);

        var detailEmpId = _currentUser.EmployeeId ?? Guid.Empty;
        var detailDeptId = _currentUser.DepartmentId ?? Guid.Empty;
        var detailSecId = _currentUser.SectionId ?? Guid.Empty;
        var corrEntity = await _exec.FirstOrDefaultAsync(_db.Query<Correspondence>().Where(x => x.Id == id), ct)!;
        var canAct = false;
        if (c.Status is not (CorrespondenceStatus.Archived or CorrespondenceStatus.Closed) && !c.WaitingBatchGroupId.HasValue && corrEntity is not null)
        {
            try { await _custody.EnsureCallerIsHolderOrDelegateAsync(corrEntity, nowUtc, ct); canAct = true; } catch { }
        }
        var delUsers = await _exec.ToListAsync(
            _db.Query<AuthorityDelegation>()
                .Where(d => d.DelegateUserId == viewerId && !d.IsCancelled && d.IncludesRoutingReply && d.StartDateUtc <= nowUtc && d.EndDateUtc >= nowUtc)
                .Select(d => d.DelegatorUserId), ct);
        var delEmpSet = delUsers.Count == 0
            ? new HashSet<Guid>()
            : (await _exec.ToListAsync(_db.Query<Domain.Entities.Iam.User>().Where(u => delUsers.Contains(u.Id) && u.IsActive && !u.IsDeleted).Select(u => u.EmployeeId), ct)).ToHashSet();

        var callerActiveRoute = rawRoutings
            .Where(r => r.Status is not (RoutingStatus.Completed or RoutingStatus.Returned or RoutingStatus.ArchivedCopy) && (
                (detailEmpId != Guid.Empty && r.ToEmployeeId == detailEmpId) ||
                (r.ToEmployeeId.HasValue && delEmpSet.Contains(r.ToEmployeeId.Value)) ||
                (!r.ToEmployeeId.HasValue && r.ToSectionId == detailSecId && r.ToDepartmentId == detailDeptId) ||
                (!r.ToEmployeeId.HasValue && !r.ToSectionId.HasValue && r.ToDepartmentId == detailDeptId)))
            .OrderByDescending(r => r.SequenceOrder)
            .FirstOrDefault();

        var waitingPendingCount = c.WaitingBatchGroupId.HasValue
            ? rawRoutings.Count(r => r.BatchGroupId == c.WaitingBatchGroupId && r.Status is not (RoutingStatus.Completed or RoutingStatus.Returned or RoutingStatus.ArchivedCopy))
            : 0;
        var canReturn = (canAct && c.CurrentHolderRoutingId.HasValue && rawRoutings.Any(r => r.Id == c.CurrentHolderRoutingId.Value))
            || (callerActiveRoute is not null && callerActiveRoute.RoutingMode is RoutingMode.SharedNeedsReply or RoutingMode.InternalAssignment);
        var canAssignInternally = (canAct || callerActiveRoute?.RoutingMode == RoutingMode.SharedNeedsReply) &&
            await _custody.CanUserAssignInternallyAsync(viewerId, detailDeptId, _currentUser.RoleCode, ct);
        var canViewFullTimeline = await _custody.CanUserViewFullTimelineAsync(id, viewerId, ct);
        var holderDeptName = c.CurrentHolderDepartmentId.HasValue ? deptNames.GetValueOrDefault(c.CurrentHolderDepartmentId.Value) : null;
        var holderEmpName = c.CurrentHolderUserId.HasValue
            ? userNames.GetValueOrDefault(c.CurrentHolderUserId.Value)
            : c.CurrentHolderEmployeeId.HasValue ? empNames.GetValueOrDefault(c.CurrentHolderEmployeeId.Value) : null;

        return new CorrespondenceDetailDto(
            c.Id, c.RegistryNumber, c.SequenceNumber, c.HijriYear, c.Direction,
            c.ClassificationAr, c.SourceTypeAr, c.Subject, c.SummaryAr, c.SearchTags,
            c.ExternalEntityId, c.ExtName, c.ExternalReferenceNumber, c.ExternalDocumentDate,
            new DateTimeOffset(c.RegisteredAtUtc, TimeSpan.Zero), c.RegisteredHijriDate,
            c.Status, c.Priority, c.SecrecyLevel,
            c.OwnerDepartmentId, c.DeptName, c.OwnerSectionId, c.SecName, c.AssignedEmployeeId, c.EmpName,
            c.DueDateUtc.HasValue ? new DateTimeOffset(c.DueDateUtc.Value, TimeSpan.Zero) : null, c.DueDateHijri,
            c.DueDateLastChangeReason, c.DueDateChangeCount, c.IsRoutingLocked, c.LockReason,
            c.NeedsReply, c.ReplyStatusAr, c.IsDelivered,
            c.DeliveredAtUtc.HasValue ? new DateTimeOffset(c.DeliveredAtUtc.Value, TimeSpan.Zero) : null,
            c.IsSettled,
            c.SettledAtUtc.HasValue ? new DateTimeOffset(c.SettledAtUtc.Value, TimeSpan.Zero) : null,
            c.SettlementNote, c.RelatedCorrespondenceId, c.SignedQrPayload,
            sla.State.ToString(), sla.RemainingWorkdays,
            routings, notes, attachments, history, recipients,
            c.CurrentHolderDepartmentId, holderDeptName, holderEmpName,
            c.WaitingMode, waitingPendingCount, canAct, canReturn, canAssignInternally,
            callerActiveRoute?.Id ?? c.CurrentHolderRoutingId,
            callerActiveRoute?.RoutingMode,
            canViewFullTimeline);
    }
}
