using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Tarasol.Api.Security;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Application.Common.Models;
using Tarasol.Application.Features.Correspondences;
using Tarasol.Domain.Enums;

namespace Tarasol.Api.Controllers;

[ApiController]
[Route("api/correspondences")]
[Authorize]
public sealed class CorrespondencesController : ControllerBase
{
    private readonly ISender _sender;
    private readonly ICorrespondenceCommunicationScopeService _commScope;
    private readonly ICurrentUserService _currentUser;

    public CorrespondencesController(
        ISender sender,
        ICorrespondenceCommunicationScopeService commScope,
        ICurrentUserService currentUser)
    {
        _sender = sender;
        _commScope = commScope;
        _currentUser = currentUser;
    }

    [HttpGet]
    [AuthorizePermission("Inbox.Read")]
    [ProducesResponseType(typeof(PagedResult<CorrespondenceListItemDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<CorrespondenceListItemDto>>> List(
        [FromQuery] CorrespondenceDirection? direction,
        [FromQuery] CorrespondenceStatus? status,
        [FromQuery] PriorityLevel? priority,
        [FromQuery] SecrecyLevel? secrecyLevel,
        [FromQuery] short? hijriYear,
        [FromQuery] Guid? departmentId,
        [FromQuery] string? search,
        [FromQuery] bool overdueOnly = false,
        [FromQuery] bool lockedOnly = false,
        [FromQuery] bool needsReplyOnly = false,
        [FromQuery] bool unreadOnly = false,
        [FromQuery] string queue = "All",
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25,
        [FromQuery] DateTime? fromUtc = null,
        [FromQuery] DateTime? toUtc = null,
        CancellationToken cancellationToken = default)
    {
        var result = await _sender.Send(
            new GetCorrespondencesQuery(
                direction, status, priority, secrecyLevel, hijriYear, departmentId,
                search, overdueOnly, lockedOnly, needsReplyOnly, unreadOnly, queue, page, pageSize,
                fromUtc, toUtc),
            cancellationToken);
        return Ok(result);
    }

    [HttpGet("{id:guid}")]
    [AuthorizePermission("Inbox.Read")]
    [ProducesResponseType(typeof(CorrespondenceDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CorrespondenceDetailDto>> GetById(Guid id, CancellationToken cancellationToken)
        => Ok(await _sender.Send(new GetCorrespondenceByIdQuery(id), cancellationToken));

    [HttpPost]
    [AuthorizePermission("Correspondence.Create")]
    [ProducesResponseType(typeof(CorrespondenceDetailDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<CorrespondenceDetailDto>> Create(
        [FromBody] CreateCorrespondenceCommand command,
        CancellationToken cancellationToken)
    {
        var created = await _sender.Send(command, cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
    }

    public sealed record UpdateCorrespondenceBody(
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

    [HttpPut("{id:guid}")]
    [AuthorizePermission("Correspondence.Edit")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateCorrespondenceBody body, CancellationToken cancellationToken)
    {
        await _sender.Send(new UpdateCorrespondenceCommand(
            id, body.Subject, body.SummaryAr, body.SearchTags, body.ClassificationAr,
            body.Priority, body.SecrecyLevel, body.ExternalEntityId,
            body.ExternalReferenceNumber, body.ExternalDocumentDate, body.NeedsReply), cancellationToken);
        return NoContent();
    }

    public sealed record LockRoutingBody(string ReasonAr);

    [HttpPost("{id:guid}/lock")]
    [AuthorizePermission("Routing.Edit")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Lock(Guid id, [FromBody] LockRoutingBody body, CancellationToken cancellationToken)
    {
        await _sender.Send(new LockRoutingCommand(id, body.ReasonAr), cancellationToken);
        return NoContent();
    }

    public sealed record UnlockRoutingBody(string? ReasonAr = null);

    [HttpPost("{id:guid}/unlock")]
    [AuthorizePermission("Routing.Edit")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Unlock(Guid id, [FromBody] UnlockRoutingBody? body = null, CancellationToken cancellationToken = default)
    {
        await _sender.Send(new UnlockRoutingCommand(id, body?.ReasonAr), cancellationToken);
        return NoContent();
    }

    public sealed record ExtendDueDateBody(int AdditionalWorkdays, string ReasonAr);
    public sealed record ExtendDueDateResponse(DateTimeOffset NewDueDateUtc);

    [HttpPost("{id:guid}/due-date")]
    [AuthorizePermission("Routing.Edit")]
    [ProducesResponseType(typeof(ExtendDueDateResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<ExtendDueDateResponse>> ExtendDueDate(Guid id, [FromBody] ExtendDueDateBody body, CancellationToken cancellationToken)
    {
        var newDue = await _sender.Send(new ExtendDueDateCommand(id, body.AdditionalWorkdays, body.ReasonAr), cancellationToken);
        return Ok(new ExtendDueDateResponse(newDue));
    }

    [HttpPost("{id:guid}/deliver")]
    [AuthorizePermission("Correspondence.Edit")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> MarkDelivered(Guid id, CancellationToken cancellationToken)
    {
        await _sender.Send(new MarkDeliveredCommand(id), cancellationToken);
        return NoContent();
    }

    public sealed record SettleBody(Guid? RelatedCorrespondenceId, string? SettlementNote);

    [HttpPost("{id:guid}/settle")]
    [AuthorizePermission("Correspondence.Edit")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Settle(Guid id, [FromBody] SettleBody body, CancellationToken cancellationToken)
    {
        await _sender.Send(new SettleCorrespondenceCommand(id, body.RelatedCorrespondenceId, body.SettlementNote), cancellationToken);
        return NoContent();
    }

    public sealed record AddNoteBody(string NoteText, bool IsConfidential, bool IsOfficialDecision);
    public sealed record SendScopedPeerNotificationBody(Guid TargetUserId, string MessageAr, Guid? RelatedRoutingId = null);
    public sealed record MarkRecipientDeliveredBody(string? RecipientName, string? ReceiptCode);

    [HttpGet("{id:guid}/allowed-notify-peers")]
    [AuthorizePermission("Inbox.Read")]
    [ProducesResponseType(typeof(IReadOnlyList<AllowedNotifyPeerDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<AllowedNotifyPeerDto>>> GetAllowedNotifyPeers(Guid id, CancellationToken cancellationToken)
    {
        var userId = _currentUser.UserId ?? throw new UnauthorizedAccessException();
        return Ok(await _commScope.GetAllowedPeersAsync(id, userId, cancellationToken));
    }

    [HttpPost("{id:guid}/notify-peer")]
    [AuthorizePermission("Routing.Create")]
    [ProducesResponseType(typeof(ScopedNotificationResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<ScopedNotificationResultDto>> NotifyPeer(Guid id, [FromBody] SendScopedPeerNotificationBody body, CancellationToken cancellationToken)
    {
        var userId = _currentUser.UserId ?? throw new UnauthorizedAccessException();
        return Ok(await _commScope.SendScopedPeerNotificationAsync(id, userId, body.TargetUserId, body.RelatedRoutingId, body.MessageAr, cancellationToken));
    }

    [HttpPost("{id:guid}/recipients/{recipientId:guid}/deliver")]
    [AuthorizePermission("Correspondence.Edit")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> MarkRecipientDelivered(Guid id, Guid recipientId, [FromBody] MarkRecipientDeliveredBody? body, CancellationToken cancellationToken)
    {
        await _sender.Send(new MarkRecipientDeliveredCommand(id, recipientId, body?.RecipientName, body?.ReceiptCode), cancellationToken);
        return NoContent();
    }

    [HttpPost("{id:guid}/notes")]
    [AuthorizePermission("Routing.Create")]
    [ProducesResponseType(typeof(CorrespondenceNoteDto), StatusCodes.Status201Created)]
    public async Task<ActionResult<CorrespondenceNoteDto>> AddNote(Guid id, [FromBody] AddNoteBody body, CancellationToken cancellationToken)
    {
        var note = await _sender.Send(new AddCorrespondenceNoteCommand(id, body.NoteText, body.IsConfidential, body.IsOfficialDecision), cancellationToken);
        return Created($"/api/correspondences/{id}", note);
    }

    [HttpDelete("{id:guid}")]
    [AuthorizePermission("Correspondence.Delete")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        await _sender.Send(new SoftDeleteCorrespondenceCommand(id), cancellationToken);
        return NoContent();
    }

    [HttpPost("{id:guid}/archive-electronic")]
    [AuthorizePermission("Inbox.Read")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> ArchiveElectronic(Guid id, CancellationToken cancellationToken)
    {
        await _sender.Send(new ArchiveElectronicCommand(id), cancellationToken);
        return NoContent();
    }

    [HttpGet("{id:guid}/timeline")]
    [AuthorizePermission("Inbox.Read")]
    [ProducesResponseType(typeof(CorrespondenceTimelineDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<CorrespondenceTimelineDto>> GetTimeline(Guid id, CancellationToken cancellationToken)
        => Ok(await _sender.Send(new GetCorrespondenceTimelineQuery(id), cancellationToken));
}
