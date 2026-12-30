using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Tarasol.Api.Security;
using Tarasol.Application.Features.Routings;
using Tarasol.Domain.Enums;

namespace Tarasol.Api.Controllers;

[ApiController]
[Route("api/routings")]
[Authorize]
public sealed class RoutingsController : ControllerBase
{
    private readonly ISender _sender;

    public RoutingsController(ISender sender)
    {
        _sender = sender;
    }

    [HttpGet("queues")]
    [AuthorizePermission("Inbox.Read")]
    [ProducesResponseType(typeof(QueueCountsDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<QueueCountsDto>> GetQueues(CancellationToken cancellationToken)
        => Ok(await _sender.Send(new GetQueueCountsQuery(), cancellationToken));

    [HttpGet("eligible-targets")]
    [AuthorizePermission("Routing.Create")]
    [ProducesResponseType(typeof(IReadOnlyList<EligibleDepartmentDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<EligibleDepartmentDto>>> GetEligibleTargets(
        [FromQuery] RoutingMode mode = RoutingMode.ExclusiveTransfer,
        CancellationToken cancellationToken = default)
        => Ok(await _sender.Send(new GetEligibleTargetsQuery(mode), cancellationToken));

    [HttpPost("batch")]
    [AuthorizePermission("Routing.Create")]
    [ProducesResponseType(typeof(IReadOnlyList<Guid>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<IReadOnlyList<Guid>>> CreateBatch(
        [FromBody] CreateRoutingBatchCommand command,
        CancellationToken cancellationToken)
        => Ok(await _sender.Send(command, cancellationToken));

    [HttpPost("{routingId:guid}/receive")]
    [AuthorizePermission("Routing.Read")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Receive(Guid routingId, CancellationToken cancellationToken)
    {
        await _sender.Send(new ReceiveRoutingCommand(routingId), cancellationToken);
        return NoContent();
    }

    public sealed record ReplyRoutingBody(string ReplyText);

    [HttpPost("{routingId:guid}/reply")]
    [AuthorizePermission("Routing.Read")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Reply(Guid routingId, [FromBody] ReplyRoutingBody body, CancellationToken cancellationToken)
    {
        await _sender.Send(new ReplyRoutingCommand(routingId, body.ReplyText), cancellationToken);
        return NoContent();
    }

    public sealed record ReturnRoutingBody(string ReasonAr);

    [HttpPost("{routingId:guid}/return")]
    [AuthorizePermission("Routing.Read")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Return(Guid routingId, [FromBody] ReturnRoutingBody body, CancellationToken cancellationToken)
    {
        await _sender.Send(new ReturnRoutingCommand(routingId, body.ReasonAr), cancellationToken);
        return NoContent();
    }

    [HttpPost("{routingId:guid}/archive-copy")]
    [AuthorizePermission("Inbox.Read")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> ArchiveCopy(Guid routingId, CancellationToken cancellationToken)
    {
        await _sender.Send(new ArchiveRoutingCopyCommand(routingId), cancellationToken);
        return NoContent();
    }

    public sealed record CompleteRoutingBody(string? CompletionNote);

    [HttpPost("{routingId:guid}/complete")]
    [AuthorizePermission("Routing.Edit")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Complete(Guid routingId, [FromBody] CompleteRoutingBody? body, CancellationToken cancellationToken)
    {
        await _sender.Send(new CompleteRoutingCommand(routingId, body?.CompletionNote), cancellationToken);
        return NoContent();
    }
}
