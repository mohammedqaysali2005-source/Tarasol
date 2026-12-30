using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Tarasol.Api.Security;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Domain.Enums;

namespace Tarasol.Api.Controllers;

[ApiController]
[Route("api/staging-batches")]
[Authorize]
public sealed class StagingBatchesController : ControllerBase
{
    private readonly IStagingBatchService _stagingService;

    public StagingBatchesController(IStagingBatchService stagingService)
    {
        _stagingService = stagingService;
    }

    public sealed record CreateBatchBody(string? ScannerDeviceName, AttachmentScanMode ScanMode = AttachmentScanMode.BatchStaging);
    public sealed record CommitBatchBody(Guid CorrespondenceId, bool MarkFirstAsPrimary = true);

    [HttpGet]
    [AuthorizePermission("Correspondence.Create")]
    public async Task<ActionResult<IReadOnlyList<StagingBatchDto>>> List(CancellationToken cancellationToken)
        => Ok(await _stagingService.ListOpenBatchesAsync(cancellationToken));

    [HttpGet("{batchId:guid}")]
    [AuthorizePermission("Correspondence.Create")]
    public async Task<ActionResult<StagingBatchDetailDto>> GetDetail(Guid batchId, CancellationToken cancellationToken)
        => Ok(await _stagingService.GetBatchDetailAsync(batchId, cancellationToken));

    [HttpPost]
    [AuthorizePermission("Correspondence.Create")]
    public async Task<ActionResult<StagingBatchDto>> Create([FromBody] CreateBatchBody body, CancellationToken cancellationToken)
        => Ok(await _stagingService.CreateBatchAsync(body.ScannerDeviceName, body.ScanMode, cancellationToken));

    [HttpPost("{batchId:guid}/pages")]
    [AuthorizePermission("Correspondence.Create")]
    [RequestSizeLimit(28_000_000)]
    [RequestFormLimits(MultipartBodyLengthLimit = 28_000_000)]
    public async Task<ActionResult<StagingBatchPageDto>> AddPage(
        Guid batchId,
        IFormFile? file,
        [FromQuery] int dpiResolution = 300,
        CancellationToken cancellationToken = default)
    {
        if (file is null || file.Length == 0)
        {
            throw new Tarasol.Domain.Exceptions.DomainRuleException("BR-FILE-EMPTY", "ملف الصفحة الممسوحة مطلوب ولا يمكن أن يكون فارغاً.");
        }
        await using var stream = file.OpenReadStream();
        var contentType = string.IsNullOrWhiteSpace(file.ContentType) ? "application/pdf" : file.ContentType;
        return Ok(await _stagingService.AddPageAsync(batchId, stream, file.FileName, contentType, dpiResolution, cancellationToken));
    }

    [HttpPost("{batchId:guid}/commit")]
    [AuthorizePermission("Correspondence.Create")]
    public async Task<ActionResult<IReadOnlyList<Guid>>> Commit(Guid batchId, [FromBody] CommitBatchBody body, CancellationToken cancellationToken)
        => Ok(await _stagingService.CommitToCorrespondenceAsync(batchId, body.CorrespondenceId, body.MarkFirstAsPrimary, cancellationToken));

    [HttpDelete("{batchId:guid}")]
    [AuthorizePermission("Correspondence.Delete")]
    public async Task<IActionResult> Discard(Guid batchId, CancellationToken cancellationToken)
    {
        await _stagingService.DiscardBatchAsync(batchId, cancellationToken);
        return NoContent();
    }
}
