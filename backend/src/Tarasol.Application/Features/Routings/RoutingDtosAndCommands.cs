using System.Text.Json;
using FluentValidation;
using MediatR;
using Tarasol.Application.Common.Exceptions;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Domain.Constants;
using Tarasol.Domain.Entities.Core;
using Tarasol.Domain.Entities.Iam;
using Tarasol.Domain.Entities.Ops;
using Tarasol.Domain.Enums;
using Tarasol.Domain.Exceptions;
using Tarasol.Domain.Services;

namespace Tarasol.Application.Features.Routings;

public sealed record RoutingTargetRequest(
    Guid ToDepartmentId,
    Guid? ToSectionId,
    Guid? ToEmployeeId,
    bool IsPrimary,
    RoutingActionType ActionType,
    string InstructionText,
    int? StepWorkdays);

public sealed record CreateRoutingBatchCommand(
    Guid CorrespondenceId,
    IReadOnlyList<RoutingTargetRequest> Targets,
    RoutingMode Mode = RoutingMode.ExclusiveTransfer,
    Guid? ParentRoutingId = null) : IRequest<IReadOnlyList<Guid>>;

public sealed class CreateRoutingBatchValidator : AbstractValidator<CreateRoutingBatchCommand>
{
    public CreateRoutingBatchValidator()
    {
        RuleFor(x => x.CorrespondenceId).NotEmpty();
        RuleFor(x => x.Mode).IsInEnum().WithMessage("نوع الإحالة غير صالح.");
        RuleFor(x => x.Targets).NotEmpty().WithMessage("يجب تحديد وجهة إحالة واحدة على الأقل.");
        RuleForEach(x => x.Targets).ChildRules(t =>
        {
            t.RuleFor(r => r.ToDepartmentId).NotEmpty();
            t.RuleFor(r => r.ActionType).IsInEnum().WithMessage("نوع الإجراء غير صالح.");
            t.RuleFor(r => r.InstructionText).NotEmpty().MaximumLength(1000);
            t.RuleFor(r => r.StepWorkdays)
                .InclusiveBetween(1, 60)
                .When(r => r.StepWorkdays.HasValue)
                .WithMessage("مدة المهلة باليوم يجب أن تكون بين 1 و60 يوم عمل.");
        });
    }
}

public sealed record ReceiveRoutingCommand(Guid RoutingId) : IRequest<Unit>;
public sealed record CompleteRoutingCommand(Guid RoutingId, string? CompletionNote) : IRequest<Unit>;
public sealed record ReplyRoutingCommand(Guid RoutingId, string ReplyText) : IRequest<Unit>;
public sealed record ReturnRoutingCommand(Guid RoutingId, string ReasonAr) : IRequest<Unit>;
public sealed record ArchiveRoutingCopyCommand(Guid RoutingId) : IRequest<Unit>;

public sealed record EligibleDepartmentDto(Guid DepartmentId, string NameAr, bool HasActiveManager, string? ManagerNameAr, bool AllowedForMode);
public sealed record GetEligibleTargetsQuery(RoutingMode Mode = RoutingMode.ExclusiveTransfer) : IRequest<IReadOnlyList<EligibleDepartmentDto>>;

public sealed record QueueCountsDto(
    int AssignedToMe,
    int AssignedToMeUnread,
    int AssignedByMe,
    int AwaitingMyReply,
    int AwaitingOthers,
    int UnreadNotifications);

public sealed record GetQueueCountsQuery() : IRequest<QueueCountsDto>;

public sealed class RoutingHandlers :
    IRequestHandler<CreateRoutingBatchCommand, IReadOnlyList<Guid>>,
    IRequestHandler<ReceiveRoutingCommand, Unit>,
    IRequestHandler<CompleteRoutingCommand, Unit>,
    IRequestHandler<ReplyRoutingCommand, Unit>,
    IRequestHandler<ReturnRoutingCommand, Unit>,
    IRequestHandler<ArchiveRoutingCopyCommand, Unit>,
    IRequestHandler<GetEligibleTargetsQuery, IReadOnlyList<EligibleDepartmentDto>>,
    IRequestHandler<GetQueueCountsQuery, QueueCountsDto>
{
    private readonly IApplicationDbContext _db;
    private readonly IAsyncQueryExecutor _exec;
    private readonly ICorrespondenceVisibilityFilter _visibility;
    private readonly ICorrespondenceCustodyService _custody;
    private readonly IHijriClockService _hijriClock;
    private readonly ICurrentUserService _currentUser;

    public RoutingHandlers(
        IApplicationDbContext db,
        IAsyncQueryExecutor exec,
        ICorrespondenceVisibilityFilter visibility,
        ICorrespondenceCustodyService custody,
        IHijriClockService hijriClock,
        ICurrentUserService currentUser)
    {
        _db = db;
        _exec = exec;
        _visibility = visibility;
        _custody = custody;
        _hijriClock = hijriClock;
        _currentUser = currentUser;
    }

    public async Task<IReadOnlyList<Guid>> Handle(CreateRoutingBatchCommand req, CancellationToken ct)
    {
        if (!await _visibility.CanAccessCorrespondenceAsync(req.CorrespondenceId, ct))
        {
            throw new NotFoundException(nameof(Correspondence), req.CorrespondenceId);
        }

        var corr = await _exec.FirstOrDefaultAsync(_db.Track<Correspondence>().Where(c => c.Id == req.CorrespondenceId), ct)
            ?? throw new NotFoundException(nameof(Correspondence), req.CorrespondenceId);

        var actorUserId = _currentUser.UserId ?? throw new UnauthorizedAccessException();
        var fromDeptId = _currentUser.DepartmentId ?? corr.OwnerDepartmentId;
        var fromRoleCode = _currentUser.RoleCode;
        var (_, todayHijri, nowOffset, holidays) = await _hijriClock.GetCalendarContextAsync(ct);
        var utcNow = nowOffset.UtcDateTime;

        var mode = req.Mode;
        Guid? onBehalfOfUserId = null;
        Guid? parentRoutingId = null;
        Guid? returnToDeptId = fromDeptId;
        Guid? returnToSecId = _currentUser.SectionId;
        Guid? returnToEmpId = _currentUser.EmployeeId;
        Guid? returnToUserId = actorUserId;
        Guid? returnToRoutingId = corr.CurrentHolderRoutingId;
        var isSubInternalOfShared = false;

        if (mode == RoutingMode.InternalAssignment && req.ParentRoutingId.HasValue)
        {
            var parentRoute = await _exec.FirstOrDefaultAsync(
                _db.Track<CorrespondenceRouting>().Where(r => r.Id == req.ParentRoutingId.Value && r.CorrespondenceId == corr.Id), ct)
                ?? throw new NotFoundException(nameof(CorrespondenceRouting), req.ParentRoutingId.Value);

            if (parentRoute.RoutingMode != RoutingMode.SharedNeedsReply ||
                parentRoute.Status is RoutingStatus.Completed or RoutingStatus.Returned or RoutingStatus.ArchivedCopy)
            {
                throw new DomainRuleException("BR-INTERNAL-PARENT", "التكليف الفرعي متاح فقط لإحالة مشتركة نشطة بانتظار الرد.");
            }

            onBehalfOfUserId = await _custody.EnsureCallerIsRoutingRecipientOrDelegateAsync(parentRoute, utcNow, ct);
            parentRoutingId = parentRoute.Id;
            fromDeptId = parentRoute.ToDepartmentId;
            isSubInternalOfShared = true;

            var hasOpenInternal = await _exec.AnyAsync(
                _db.Query<CorrespondenceRouting>().Where(r =>
                    r.ParentRoutingId == parentRoute.Id &&
                    r.RoutingMode == RoutingMode.InternalAssignment &&
                    r.Status != RoutingStatus.Completed &&
                    r.Status != RoutingStatus.Returned),
                ct);
            if (hasOpenInternal)
            {
                throw new DomainRuleException("BR-INTERNAL-ACTIVE", "يوجد تكليف داخلي نشط بالفعل لهذه النسخة الفرعية.");
            }

            if (req.Targets.Count != 1)
            {
                throw new DomainRuleException("BR-ROUTE-INTERNAL-ONE", "التكليف الداخلي يُوجَّه لموظف واحد داخل الجهة.");
            }
        }
        else
        {
            // Enforce single-holder custody on the server!
            onBehalfOfUserId = await _custody.EnsureCallerIsHolderOrDelegateAsync(corr, utcNow, ct);
            RoutingWorkflowPolicy.ValidateBatchShape(corr, mode, req.Targets.Count);

            parentRoutingId = corr.CurrentHolderRoutingId;
            returnToDeptId = corr.CurrentHolderDepartmentId ?? fromDeptId;
            returnToSecId = corr.CurrentHolderSectionId ?? _currentUser.SectionId;
            returnToEmpId = corr.CurrentHolderEmployeeId ?? _currentUser.EmployeeId;
            returnToUserId = corr.CurrentHolderUserId ?? actorUserId;
            returnToRoutingId = corr.CurrentHolderRoutingId;
        }

        if (mode == RoutingMode.InternalAssignment)
        {
            var canAssign = await _custody.CanUserAssignInternallyAsync(onBehalfOfUserId ?? actorUserId, fromDeptId, fromRoleCode, ct);
            if (!canAssign)
            {
                throw new ForbiddenAccessException("BR-INTERNAL-PERM", "لا تملك صلاحية تكليف موظف داخل الجهة (يمكن ضبطها من لوحة التحكم).");
            }
            var target = req.Targets[0];
            if (!target.ToEmployeeId.HasValue)
            {
                throw new DomainRuleException("BR-INTERNAL-EMP", "يجب اختيار موظف محدد للتكليف الداخلي.");
            }
            if (target.ToDepartmentId != fromDeptId)
            {
                throw new DomainRuleException("BR-INTERNAL-SAME-DEPT", "التكليف الداخلي مسموح لموظفي نفس الإدارة فقط.");
            }
        }

        // Validate ALL targets BEFORE mutating state
        var resolvedTargets = new List<(RoutingTargetRequest Req, ResolvedRoutingRecipient Recipient)>(req.Targets.Count);
        var batchKeys = new HashSet<(Guid, Guid?, Guid?)>();

        foreach (var target in req.Targets)
        {
            var recipient = await _custody.ResolveRecipientAsync(target.ToDepartmentId, target.ToSectionId, target.ToEmployeeId, ct);
            if (!batchKeys.Add((recipient.DepartmentId, recipient.SectionId, recipient.EmployeeId)))
            {
                throw new DomainRuleException("BR-ROUTE-DUP-BATCH", "تم تكرار نفس الجهة أو الموظف ضمن نفس الإحالة.");
            }

            if (mode != RoutingMode.InternalAssignment)
            {
                await _custody.EnsureRoutingRuleAllowedAsync(fromDeptId, fromRoleCode, recipient.DepartmentId, recipient.RoleCode, mode, ct);
            }

            resolvedTargets.Add((target, recipient));
        }

        // Mark previous holder routing as completed on ExclusiveTransfer so history reflects handoff cleanly
        if (mode == RoutingMode.ExclusiveTransfer && corr.CurrentHolderRoutingId.HasValue)
        {
            var prevHolding = await _exec.FirstOrDefaultAsync(
                _db.Track<CorrespondenceRouting>().Where(r => r.Id == corr.CurrentHolderRoutingId.Value), ct);
            if (prevHolding is not null && prevHolding.Status is not (RoutingStatus.Completed or RoutingStatus.Returned or RoutingStatus.ArchivedCopy))
            {
                prevHolding.Complete(utcNow, actorUserId);
            }
        }

        var existingMaxOrder = await _exec.ToListAsync(
            _db.Query<CorrespondenceRouting>().Where(r => r.CorrespondenceId == corr.Id).Select(r => r.SequenceOrder), ct);
        var nextOrder = existingMaxOrder.Count > 0 ? existingMaxOrder.Max() + 1 : 1;

        var batchGroupId = mode == RoutingMode.ExclusiveTransfer ? (Guid?)null : Guid.NewGuid();
        var createdIds = new List<Guid>(resolvedTargets.Count);
        var actorName = await _custody.GetUserDisplayNameAsync(actorUserId, ct) ?? _currentUser.Username ?? "موظف";
        var onBehalfName = onBehalfOfUserId.HasValue ? await _custody.GetUserDisplayNameAsync(onBehalfOfUserId, ct) : null;
        var behalfSuffix = !string.IsNullOrWhiteSpace(onBehalfName) ? $" (بالإنابة عن {onBehalfName})" : string.Empty;

        foreach (var (target, recipient) in resolvedTargets)
        {
            var stepDueUtc = target.StepWorkdays.HasValue
                ? WorkdayCalculator.ComputeDueDateUtc(nowOffset, target.StepWorkdays.Value, holidays).UtcDateTime
                : corr.DueDateUtc;

            var isPrimaryRow = mode is RoutingMode.ExclusiveTransfer or RoutingMode.SharedNeedsReply;
            var actionType = mode switch
            {
                RoutingMode.SharedForInfo => RoutingActionType.CcCopy,
                RoutingMode.SharedNeedsReply => RoutingActionType.ReferForOpinion,
                RoutingMode.InternalAssignment => RoutingActionType.Reassign,
                _ => RoutingActionType.Forward
            };

            var routing = new CorrespondenceRouting(
                corr.Id,
                nextOrder++,
                actorUserId,
                fromDeptId,
                recipient.DepartmentId,
                recipient.SectionId,
                recipient.EmployeeId,
                isPrimaryRow,
                actionType,
                target.InstructionText,
                utcNow,
                todayHijri,
                stepDueUtc,
                deliveryManifestNumber: null,
                routingMode: mode,
                parentRoutingId: parentRoutingId,
                batchGroupId: batchGroupId,
                actedOnBehalfOfUserId: onBehalfOfUserId);

            _db.Add(routing);
            createdIds.Add(routing.Id);

            var modeLabel = RoutingWorkflowPolicy.GetRoutingModeLabelAr(mode);
            _db.Add(new NotificationItem(
                recipient.UserId,
                corr.Id,
                "Routing",
                $"{modeLabel}: {corr.RegistryNumber}",
                $"{corr.Subject} — {target.InstructionText}{behalfSuffix}",
                corr.Priority >= PriorityLevel.Urgent ? "Urgent" : "Info",
                utcNow));

            _db.Add(new OutboxMessage(
                utcNow,
                "RoutingReceived",
                JsonSerializer.Serialize(new
                {
                    TargetUserId = recipient.UserId.ToString(),
                    TargetDepartmentId = (string?)null,
                    TargetSectionId = (string?)null,
                    routingId = routing.Id,
                    correspondenceId = corr.Id,
                    registryNumber = corr.RegistryNumber,
                    subject = corr.Subject,
                    fromUserName = $"{actorName}{behalfSuffix}",
                    isPrimary = isPrimaryRow,
                    routingMode = mode.ToString(),
                    replyRequired = mode is RoutingMode.SharedNeedsReply or RoutingMode.InternalAssignment,
                    dueDateUtc = stepDueUtc,
                    serverTimestampUtc = nowOffset
                })));
        }

        // Update single-holder custody immediately on the server
        if (!isSubInternalOfShared)
        {
            if (mode == RoutingMode.ExclusiveTransfer)
            {
                var first = resolvedTargets[0].Recipient;
                corr.TransferHolder(first.DepartmentId, first.SectionId, first.EmployeeId, first.UserId, createdIds[0], utcNow, actorUserId);
            }
            else if (mode == RoutingMode.SharedNeedsReply)
            {
                corr.EnterWaitingState(batchGroupId!.Value, RoutingMode.SharedNeedsReply, returnToDeptId, returnToSecId, returnToEmpId, returnToUserId, returnToRoutingId, utcNow, actorUserId);
            }
            else if (mode == RoutingMode.SharedForInfo)
            {
                corr.EnterWaitingState(batchGroupId!.Value, RoutingMode.SharedForInfo, null, null, null, null, null, utcNow, actorUserId);
            }
            else if (mode == RoutingMode.InternalAssignment)
            {
                corr.EnterWaitingState(batchGroupId!.Value, RoutingMode.InternalAssignment, returnToDeptId, returnToSecId, returnToEmpId, returnToUserId, returnToRoutingId, utcNow, actorUserId);
            }

            if (corr.Status is CorrespondenceStatus.Registered or CorrespondenceStatus.UnderStudy or CorrespondenceStatus.Replied)
            {
                corr.TransitionStatus(CorrespondenceStatus.Routed, utcNow, actorUserId);
            }
        }

        var modeTitle = RoutingWorkflowPolicy.GetRoutingModeLabelAr(mode);
        var recipientSummary = string.Join("، ", resolvedTargets.Select(x => x.Recipient.FullNameAr));
        _db.Add(new CorrespondenceHistoryEntry(
            corr.Id, utcNow, todayHijri, actorUserId, $"{actorName}{behalfSuffix}",
            "Route", $"تم إرسال «{modeTitle}» إلى: {recipientSummary}"));

        await _db.SaveChangesAsync(ct);
        return createdIds;
    }

    public async Task<Unit> Handle(ReceiveRoutingCommand req, CancellationToken ct)
    {
        var routing = await _exec.FirstOrDefaultAsync(_db.Track<CorrespondenceRouting>().Where(r => r.Id == req.RoutingId), ct)
            ?? throw new NotFoundException(nameof(CorrespondenceRouting), req.RoutingId);

        if (!await _visibility.CanAccessCorrespondenceAsync(routing.CorrespondenceId, ct))
        {
            throw new NotFoundException(nameof(CorrespondenceRouting), req.RoutingId);
        }

        var (_, todayHijri, nowOffset, _) = await _hijriClock.GetCalendarContextAsync(ct);
        var utcNow = nowOffset.UtcDateTime;
        var onBehalfOfUserId = await _custody.EnsureCallerIsRoutingRecipientOrDelegateAsync(routing, utcNow, ct);

        var actorId = _currentUser.UserId ?? Guid.Empty;
        routing.MarkReceived(utcNow, actorId, onBehalfOfUserId);

        var actorName = await _custody.GetUserDisplayNameAsync(actorId, ct) ?? _currentUser.Username ?? "موظف";
        var onBehalfName = onBehalfOfUserId.HasValue ? await _custody.GetUserDisplayNameAsync(onBehalfOfUserId, ct) : null;
        var behalfSuffix = !string.IsNullOrWhiteSpace(onBehalfName) ? $" (بالإنابة عن {onBehalfName})" : string.Empty;

        _db.Add(new CorrespondenceHistoryEntry(
            routing.CorrespondenceId, utcNow, todayHijri, actorId, $"{actorName}{behalfSuffix}",
            "RoutingReceived", $"تم تأكيد استلام الإحالة من {actorName}{behalfSuffix}"));

        await _db.SaveChangesAsync(ct);
        return Unit.Value;
    }

    public Task<Unit> Handle(CompleteRoutingCommand req, CancellationToken ct)
        => Handle(new ReplyRoutingCommand(req.RoutingId, string.IsNullOrWhiteSpace(req.CompletionNote) ? "تم الإنجاز." : req.CompletionNote!), ct);

    public async Task<Unit> Handle(ReplyRoutingCommand req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.ReplyText))
        {
            throw new DomainRuleException("BR-REPLY-EMPTY", "يرجى كتابة نص الرد قبل الإرسال.");
        }

        var routing = await _exec.FirstOrDefaultAsync(_db.Track<CorrespondenceRouting>().Where(r => r.Id == req.RoutingId), ct)
            ?? throw new NotFoundException(nameof(CorrespondenceRouting), req.RoutingId);

        if (!await _visibility.CanAccessCorrespondenceAsync(routing.CorrespondenceId, ct))
        {
            throw new NotFoundException(nameof(CorrespondenceRouting), req.RoutingId);
        }

        if (routing.RoutingMode == RoutingMode.SharedForInfo)
        {
            throw new DomainRuleException("BR-INFO-NO-REPLY", "نسخة الاطلاع لا تقبل رداً؛ يمكنك أرشفة نسختك فقط.");
        }

        var (_, todayHijri, nowOffset, _) = await _hijriClock.GetCalendarContextAsync(ct);
        var utcNow = nowOffset.UtcDateTime;
        var onBehalfOfUserId = await _custody.EnsureCallerIsRoutingRecipientOrDelegateAsync(routing, utcNow, ct);
        var actorId = _currentUser.UserId ?? Guid.Empty;

        var corr = await _exec.FirstOrDefaultAsync(_db.Track<Correspondence>().Where(c => c.Id == routing.CorrespondenceId), ct)
            ?? throw new NotFoundException(nameof(Correspondence), routing.CorrespondenceId);

        if (corr.Status is CorrespondenceStatus.Archived or CorrespondenceStatus.Closed)
        {
            throw new DomainRuleException("BR-ARCHIVE-IMMUTABLE", "المعاملة مؤرشفة ولا تقبل ردوداً جديدة.");
        }

        // If this is a SharedNeedsReply branch that has an open internal assignment, block until employee replies to manager!
        if (routing.RoutingMode == RoutingMode.SharedNeedsReply)
        {
            var hasOpenSubInternal = await _exec.AnyAsync(
                _db.Query<CorrespondenceRouting>().Where(r =>
                    r.ParentRoutingId == routing.Id &&
                    r.RoutingMode == RoutingMode.InternalAssignment &&
                    r.Status != RoutingStatus.Completed &&
                    r.Status != RoutingStatus.Returned),
                ct);
            if (hasOpenSubInternal)
            {
                throw new DomainRuleException("BR-INTERNAL-PENDING", "بانتظار رد الموظف المكلَّف داخل إدارتك قبل إرسال الرد النهائي.");
            }
        }

        routing.RecordReply(req.ReplyText, utcNow, actorId, onBehalfOfUserId);

        var actorName = await _custody.GetUserDisplayNameAsync(actorId, ct) ?? _currentUser.Username ?? "موظف";
        var onBehalfName = onBehalfOfUserId.HasValue ? await _custody.GetUserDisplayNameAsync(onBehalfOfUserId, ct) : null;
        var behalfSuffix = !string.IsNullOrWhiteSpace(onBehalfName) ? $" (بالإنابة عن {onBehalfName})" : string.Empty;

        var replyNote = $"رد من {actorName}{behalfSuffix}: {req.ReplyText.Trim()}";
        _db.Add(new CorrespondenceNote(corr.Id, actorId, _currentUser.DepartmentId ?? routing.ToDepartmentId, replyNote, false, true, utcNow, routing.FromUserId, routing.Id, isManagerNotification: false));
        _db.Add(new CorrespondenceHistoryEntry(corr.Id, utcNow, todayHijri, actorId, $"{actorName}{behalfSuffix}", "RoutingReply", replyNote));

        if (routing.FromUserId != Guid.Empty && routing.FromUserId != actorId)
        {
            _db.Add(new NotificationItem(
                routing.FromUserId, corr.Id, "ReplyPosted",
                $"وصل رد على {corr.RegistryNumber}", replyNote, "Info", utcNow));

            _db.Add(new OutboxMessage(utcNow, "ReplyPosted", JsonSerializer.Serialize(new
            {
                TargetUserId = routing.FromUserId.ToString(),
                correspondenceId = corr.Id,
                registryNumber = corr.RegistryNumber,
                subject = corr.Subject,
                senderUserId = actorId,
                senderNameAr = $"{actorName}{behalfSuffix}",
                messageAr = replyNote,
                serverTimestampUtc = nowOffset
            })));
        }

        // Check if batch is now fully completed -> auto-return responsibility to sender!
        if (routing.BatchGroupId.HasValue &&
            corr.WaitingBatchGroupId == routing.BatchGroupId &&
            corr.WaitingMode is RoutingMode.SharedNeedsReply or RoutingMode.InternalAssignment)
        {
            var pendingOthers = await _exec.AnyAsync(
                _db.Query<CorrespondenceRouting>().Where(r =>
                    r.BatchGroupId == routing.BatchGroupId &&
                    r.Id != routing.Id &&
                    r.Status != RoutingStatus.Completed &&
                    r.Status != RoutingStatus.Returned),
                ct);

            if (!pendingOthers)
            {
                var returnTargetUserId = corr.WaitingReturnToUserId;
                corr.ClearWaitingAndRestoreHolder(utcNow, actorId);
                _db.Add(new CorrespondenceHistoryEntry(
                    corr.Id, utcNow, todayHijri, actorId, "النظام",
                    "ResponsibilityReturned",
                    routing.RoutingMode == RoutingMode.InternalAssignment
                        ? "اكتمل رد الموظف المكلَّف وعادت المعاملة إلى المدير."
                        : "اكتملت جميع الردود وعادت المعاملة إلى المُحيل كمسؤول أساسي."));

                if (returnTargetUserId.HasValue && returnTargetUserId.Value != Guid.Empty)
                {
                    _db.Add(new NotificationItem(
                        returnTargetUserId.Value, corr.Id, "Routing",
                        $"عادت المعاملة إليك: {corr.RegistryNumber}",
                        routing.RoutingMode == RoutingMode.InternalAssignment
                            ? $"رد الموظف المكلَّف على المعاملة {corr.RegistryNumber}."
                            : $"اكتملت جميع الردود المطلوبة على المعاملة {corr.RegistryNumber} وعادت إلى مسؤوليتك.",
                        "Info", utcNow));

                    _db.Add(new OutboxMessage(utcNow, "InboxCountsChanged", JsonSerializer.Serialize(new
                    {
                        TargetUserId = returnTargetUserId.Value.ToString(),
                        serverTimestampUtc = nowOffset
                    })));
                }
            }
        }

        await _db.SaveChangesAsync(ct);
        return Unit.Value;
    }

    public async Task<Unit> Handle(ReturnRoutingCommand req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.ReasonAr))
        {
            throw new DomainRuleException("BR-RETURN-REASON", "يجب كتابة سبب إرجاع المعاملة.");
        }

        var routing = await _exec.FirstOrDefaultAsync(_db.Track<CorrespondenceRouting>().Where(r => r.Id == req.RoutingId), ct)
            ?? throw new NotFoundException(nameof(CorrespondenceRouting), req.RoutingId);

        if (!await _visibility.CanAccessCorrespondenceAsync(routing.CorrespondenceId, ct))
        {
            throw new NotFoundException(nameof(CorrespondenceRouting), req.RoutingId);
        }

        if (routing.RoutingMode == RoutingMode.SharedForInfo)
        {
            throw new DomainRuleException("BR-INFO-NO-RETURN", "نسخة الاطلاع لا تُرجَع؛ يمكنك أرشفة نسختك فقط.");
        }

        var (_, todayHijri, nowOffset, _) = await _hijriClock.GetCalendarContextAsync(ct);
        var utcNow = nowOffset.UtcDateTime;
        var onBehalfOfUserId = await _custody.EnsureCallerIsRoutingRecipientOrDelegateAsync(routing, utcNow, ct);
        var actorId = _currentUser.UserId ?? Guid.Empty;

        var corr = await _exec.FirstOrDefaultAsync(_db.Track<Correspondence>().Where(c => c.Id == routing.CorrespondenceId), ct)
            ?? throw new NotFoundException(nameof(Correspondence), routing.CorrespondenceId);

        if (corr.Status is CorrespondenceStatus.Archived or CorrespondenceStatus.Closed)
        {
            throw new DomainRuleException("BR-ARCHIVE-IMMUTABLE", "المعاملة مؤرشفة ولا يمكن إرجاعها.");
        }

        // Reject returning if caller is holding a correspondence that is currently waiting on children
        if (routing.RoutingMode is RoutingMode.ExclusiveTransfer or RoutingMode.ReturnToSender &&
            corr.WaitingBatchGroupId.HasValue)
        {
            throw new DomainRuleException("BR-ROUTE-WAITING", "المعاملة بانتظار ردود أو إجراء داخلي ولا يمكن إرجاعها الآن.");
        }

        var actorName = await _custody.GetUserDisplayNameAsync(actorId, ct) ?? _currentUser.Username ?? "موظف";
        var onBehalfName = onBehalfOfUserId.HasValue ? await _custody.GetUserDisplayNameAsync(onBehalfOfUserId, ct) : null;
        var behalfSuffix = !string.IsNullOrWhiteSpace(onBehalfName) ? $" (بالإنابة عن {onBehalfName})" : string.Empty;

        routing.MarkReturned(req.ReasonAr, utcNow, actorId, onBehalfOfUserId);

        if (routing.RoutingMode is RoutingMode.ExclusiveTransfer or RoutingMode.ReturnToSender)
        {
            // Restore responsibility strictly to the exact user who referred this hop!
            var prevSenderUser = await _exec.FirstOrDefaultAsync(
                _db.Query<User>().Where(u => u.Id == routing.FromUserId), ct);

            var existingOrders = await _exec.ToListAsync(
                _db.Query<CorrespondenceRouting>().Where(r => r.CorrespondenceId == corr.Id).Select(r => r.SequenceOrder), ct);
            var nextOrder = existingOrders.Count > 0 ? existingOrders.Max() + 1 : 1;

            var returnRow = new CorrespondenceRouting(
                corr.Id,
                nextOrder,
                actorId,
                routing.ToDepartmentId,
                routing.FromDepartmentId,
                prevSenderUser?.EmployeeId is not null
                    ? await _exec.FirstOrDefaultAsync(_db.Query<Employee>().Where(e => e.Id == prevSenderUser.EmployeeId).Select(e => e.SectionId), ct)
                    : null,
                prevSenderUser?.EmployeeId,
                isPrimary: true,
                RoutingActionType.ReturnForRevision,
                $"إرجاع بسبب: {req.ReasonAr.Trim()}",
                utcNow,
                todayHijri,
                corr.DueDateUtc,
                deliveryManifestNumber: null,
                routingMode: RoutingMode.ReturnToSender,
                parentRoutingId: routing.ParentRoutingId,
                batchGroupId: null,
                actedOnBehalfOfUserId: onBehalfOfUserId);

            _db.Add(returnRow);
            corr.TransferHolder(
                routing.FromDepartmentId,
                returnRow.ToSectionId,
                prevSenderUser?.EmployeeId,
                routing.FromUserId,
                returnRow.Id,
                utcNow,
                actorId);

            _db.Add(new NotificationItem(
                routing.FromUserId, corr.Id, "Routing",
                $"أُرجعت المعاملة إليك: {corr.RegistryNumber}",
                $"أرجعها {actorName}{behalfSuffix} — السبب: {req.ReasonAr.Trim()}",
                "Warning", utcNow));

            _db.Add(new OutboxMessage(utcNow, "InboxCountsChanged", JsonSerializer.Serialize(new
            {
                TargetUserId = routing.FromUserId.ToString(),
                serverTimestampUtc = nowOffset
            })));
        }
        else if (routing.BatchGroupId.HasValue &&
                 corr.WaitingBatchGroupId == routing.BatchGroupId)
        {
            var pendingOthers = await _exec.AnyAsync(
                _db.Query<CorrespondenceRouting>().Where(r =>
                    r.BatchGroupId == routing.BatchGroupId &&
                    r.Id != routing.Id &&
                    r.Status != RoutingStatus.Completed &&
                    r.Status != RoutingStatus.Returned),
                ct);

            if (!pendingOthers)
            {
                var returnTargetUserId = corr.WaitingReturnToUserId;
                corr.ClearWaitingAndRestoreHolder(utcNow, actorId);
                if (returnTargetUserId.HasValue && returnTargetUserId.Value != Guid.Empty)
                {
                    _db.Add(new NotificationItem(
                        returnTargetUserId.Value, corr.Id, "Routing",
                        $"عادت المعاملة إليك بعد الإرجاع: {corr.RegistryNumber}",
                        $"أُرجعت خطوة من {actorName}{behalfSuffix} — السبب: {req.ReasonAr.Trim()}",
                        "Warning", utcNow));
                }
            }
        }
        else if (routing.RoutingMode == RoutingMode.InternalAssignment && routing.FromUserId != Guid.Empty)
        {
            _db.Add(new NotificationItem(
                routing.FromUserId, corr.Id, "Routing",
                $"إرجاع تكليف داخلي: {corr.RegistryNumber}",
                $"أرجعه {actorName}{behalfSuffix} — السبب: {req.ReasonAr.Trim()}",
                "Warning", utcNow));
        }

        _db.Add(new CorrespondenceHistoryEntry(
            corr.Id, utcNow, todayHijri, actorId, $"{actorName}{behalfSuffix}",
            "RoutingReturned", $"تم إرجاع المعاملة — السبب: {req.ReasonAr.Trim()}"));

        await _db.SaveChangesAsync(ct);
        return Unit.Value;
    }

    public async Task<Unit> Handle(ArchiveRoutingCopyCommand req, CancellationToken ct)
    {
        var routing = await _exec.FirstOrDefaultAsync(_db.Track<CorrespondenceRouting>().Where(r => r.Id == req.RoutingId), ct)
            ?? throw new NotFoundException(nameof(CorrespondenceRouting), req.RoutingId);

        if (!await _visibility.CanAccessCorrespondenceAsync(routing.CorrespondenceId, ct))
        {
            throw new NotFoundException(nameof(CorrespondenceRouting), req.RoutingId);
        }

        var (_, todayHijri, nowOffset, _) = await _hijriClock.GetCalendarContextAsync(ct);
        var utcNow = nowOffset.UtcDateTime;
        var onBehalfOfUserId = await _custody.EnsureCallerIsRoutingRecipientOrDelegateAsync(routing, utcNow, ct);
        var actorId = _currentUser.UserId ?? Guid.Empty;

        routing.MarkCopyArchived(utcNow, actorId, onBehalfOfUserId);

        var actorName = await _custody.GetUserDisplayNameAsync(actorId, ct) ?? _currentUser.Username ?? "موظف";
        var onBehalfName = onBehalfOfUserId.HasValue ? await _custody.GetUserDisplayNameAsync(onBehalfOfUserId, ct) : null;
        var behalfSuffix = !string.IsNullOrWhiteSpace(onBehalfName) ? $" (بالإنابة عن {onBehalfName})" : string.Empty;

        _db.Add(new CorrespondenceHistoryEntry(
            routing.CorrespondenceId, utcNow, todayHijri, actorId, $"{actorName}{behalfSuffix}",
            "ArchiveCopy", $"تمت أرشفة نسخة الاطلاع من {actorName}{behalfSuffix}"));

        if (routing.BatchGroupId.HasValue)
        {
            var remainingUnarchived = await _exec.AnyAsync(
                _db.Query<CorrespondenceRouting>().Where(r =>
                    r.BatchGroupId == routing.BatchGroupId &&
                    r.Id != routing.Id &&
                    r.Status != RoutingStatus.ArchivedCopy),
                ct);

            if (!remainingUnarchived)
            {
                var corr = await _exec.FirstOrDefaultAsync(_db.Track<Correspondence>().Where(c => c.Id == routing.CorrespondenceId), ct);
                if (corr is not null && corr.Status is not (CorrespondenceStatus.Archived or CorrespondenceStatus.Closed))
                {
                    corr.ArchiveElectronically(utcNow, actorId);
                    _db.Add(new CorrespondenceHistoryEntry(
                        corr.Id, utcNow, todayHijri, actorId, "النظام",
                        "Archive", "أُرّشفت المعاملة وانتهت تلقائياً بعد أرشفة جميع الجهات لنسخ الاطلاع."));
                }
            }
        }

        await _db.SaveChangesAsync(ct);
        return Unit.Value;
    }

    public async Task<IReadOnlyList<EligibleDepartmentDto>> Handle(GetEligibleTargetsQuery req, CancellationToken ct)
    {
        var fromDeptId = _currentUser.DepartmentId ?? Guid.Empty;
        var fromRoleCode = _currentUser.RoleCode;
        var allowedDeptIds = (await _custody.GetEligibleDepartmentIdsForCallerAsync(fromDeptId, fromRoleCode, req.Mode, ct)).ToHashSet();

        var depts = await _exec.ToListAsync(
            _db.Query<Department>().Where(d => d.IsActive).OrderBy(d => d.DisplayOrder).ThenBy(d => d.NameAr)
                .Select(d => new { d.Id, d.NameAr, d.ManagerEmployeeId }), ct);

        var mgrEmpIds = depts.Where(d => d.ManagerEmployeeId.HasValue).Select(d => d.ManagerEmployeeId!.Value).Distinct().ToList();
        var activeManagers = mgrEmpIds.Count == 0
            ? new Dictionary<Guid, string>()
            : (await _exec.ToListAsync(
                _db.Query<User>()
                    .Where(u => mgrEmpIds.Contains(u.EmployeeId) && u.IsActive && !u.IsDeleted && !u.ExcludeFromInboxes && u.Employee.IsActive)
                    .Select(u => new { u.EmployeeId, u.Employee.FullNameAr }), ct))
              .GroupBy(x => x.EmployeeId)
              .ToDictionary(g => g.Key, g => g.First().FullNameAr);

        return depts.Select(d =>
        {
            var hasMgr = d.ManagerEmployeeId.HasValue && activeManagers.ContainsKey(d.ManagerEmployeeId.Value);
            var mgrName = hasMgr ? activeManagers[d.ManagerEmployeeId!.Value] : null;
            var allowed = req.Mode == RoutingMode.InternalAssignment
                ? d.Id == fromDeptId
                : allowedDeptIds.Contains(d.Id);
            return new EligibleDepartmentDto(d.Id, d.NameAr, hasMgr, mgrName, allowed);
        }).ToList();
    }

    public async Task<QueueCountsDto> Handle(GetQueueCountsQuery req, CancellationToken ct)
    {
        var userId = _currentUser.UserId ?? Guid.Empty;
        var empId = _currentUser.EmployeeId ?? Guid.Empty;
        var deptId = _currentUser.DepartmentId ?? Guid.Empty;
        var secId = _currentUser.SectionId ?? Guid.Empty;

        var (_, _, nowOffset, _) = await _hijriClock.GetCalendarContextAsync(ct);
        var nowUtc = nowOffset.UtcDateTime;
        var activeDel = await _exec.ToListAsync(
            _db.Query<AuthorityDelegation>()
                .Where(d => d.DelegateUserId == userId && !d.IsCancelled && d.IncludesRoutingReply && d.StartDateUtc <= nowUtc && d.EndDateUtc >= nowUtc)
                .Select(d => new { d.DelegatorUserId, d.DepartmentId }),
            ct);
        var delUserIds = activeDel.Select(d => d.DelegatorUserId).Distinct().ToList();
        var delEmpIds = new List<Guid>();
        if (delUserIds.Count > 0)
        {
            var delUsers = await _exec.ToListAsync(
                _db.Query<User>().Where(u => delUserIds.Contains(u.Id) && u.IsActive && !u.IsDeleted).Select(u => u.EmployeeId),
                ct);
            delEmpIds.AddRange(delUsers.Distinct());
        }

        var vis = await _visibility.ApplyVisibilityFilterAsync(_db.Query<Correspondence>(), ct);
        var openVis = vis.Where(c => !c.IsSettled && c.Status != CorrespondenceStatus.Archived && c.Status != CorrespondenceStatus.Closed);

        // Assigned to me: I hold it OR have an unarchived SharedForInfo copy OR an active InternalAssignment/SharedNeedsReply
        var assignedToMeQuery = openVis.Where(c =>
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
                    (!r.ToEmployeeId.HasValue && !r.ToSectionId.HasValue && r.ToDepartmentId == deptId))));

        var assignedToMe = await _exec.CountAsync(assignedToMeQuery, ct);
        var assignedToMeUnread = await _exec.CountAsync(
            assignedToMeQuery.Where(c => !c.ReadReceipts.Any(rr => rr.UserId == userId)), ct);
        var assignedByMe = await _exec.CountAsync(
            vis.Where(c => c.Routings.Any(r => !r.IsDeleted && (r.FromUserId == userId || delUserIds.Contains(r.FromUserId)))), ct);
        var awaitingMyReply = await _exec.CountAsync(
            openVis.Where(c => c.Routings.Any(r => !r.IsDeleted &&
                (r.RoutingMode == RoutingMode.SharedNeedsReply || r.RoutingMode == RoutingMode.InternalAssignment) &&
                r.Status != RoutingStatus.Completed &&
                r.Status != RoutingStatus.Returned && (
                    (empId != Guid.Empty && r.ToEmployeeId == empId) ||
                    (r.ToEmployeeId.HasValue && delEmpIds.Contains(r.ToEmployeeId.Value)) ||
                    (!r.ToEmployeeId.HasValue && r.ToSectionId.HasValue && r.ToSectionId == secId && r.ToDepartmentId == deptId) ||
                    (!r.ToEmployeeId.HasValue && !r.ToSectionId.HasValue && r.ToDepartmentId == deptId)))),
            ct);
        var awaitingOthers = await _exec.CountAsync(
            openVis.Where(c =>
                (c.WaitingBatchGroupId != null && (c.WaitingReturnToUserId == userId || (c.WaitingReturnToUserId.HasValue && delUserIds.Contains(c.WaitingReturnToUserId.Value)))) ||
                c.Routings.Any(r => !r.IsDeleted &&
                    (r.FromUserId == userId || delUserIds.Contains(r.FromUserId)) &&
                    (r.RoutingMode == RoutingMode.SharedNeedsReply || r.RoutingMode == RoutingMode.SharedForInfo || r.RoutingMode == RoutingMode.InternalAssignment) &&
                    r.Status != RoutingStatus.Completed &&
                    r.Status != RoutingStatus.Returned &&
                    r.Status != RoutingStatus.ArchivedCopy)),
            ct);
        var unreadNotifs = await _exec.CountAsync(
            _db.Query<NotificationItem>().Where(n => n.RecipientUserId == userId && !n.IsRead), ct);

        return new QueueCountsDto(assignedToMe, assignedToMeUnread, assignedByMe, awaitingMyReply, awaitingOthers, unreadNotifs);
    }
}
