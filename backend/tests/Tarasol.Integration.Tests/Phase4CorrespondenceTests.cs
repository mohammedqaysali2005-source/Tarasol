using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Application.Features.Correspondences;
using Tarasol.Domain.Enums;
using Tarasol.Infrastructure.Persistence;
using Xunit;

namespace Tarasol.Integration.Tests;

[Collection("Phase5ApiCollection")]
public sealed class Phase4CorrespondenceTests
{
    private readonly Phase5ApiWebAppFactory _factory;

    public Phase4CorrespondenceTests(Phase5ApiWebAppFactory factory)
    {
        _factory = factory;
    }

    private async Task<(HttpClient Client, AuthLoginResponse Session)> LoginAsync(string username)
    {
        var client = _factory.CreateClient();
        var resp = await client.PostAsJsonAsync("/api/auth/login", new
        {
            username,
            password = Phase5ApiWebAppFactory.SeedPassword,
            clientApp = "DesktopWpf",
            deviceName = "Phase4Test"
        });
        resp.StatusCode.Should().Be(HttpStatusCode.OK, await resp.Content.ReadAsStringAsync());
        var body = (await resp.Content.ReadFromJsonAsync<AuthLoginResponse>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body.AccessToken);
        return (client, body);
    }

    [Fact]
    public async Task Phase4_NoSequenceGapOnValidationFail_LinkedReply_A5Voucher_UnlockReason_And_DeliveredStatus()
    {
        var (chairClient, chairSess) = await LoginAsync("chairman");

        // 1. Register first inbound -> seq N
        var c1Resp = await chairClient.PostAsJsonAsync("/api/correspondences", new CreateCorrespondenceCommand(
            CorrespondenceDirection.Inbound, "خطاب", "جهة خارجية", "وارد أول — فحص التسلسل",
            null, null, null, "EXT-1", DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1)),
            PriorityLevel.Normal, SecrecyLevel.Public,
            chairSess.User.DepartmentId, null, null, null, true));
        c1Resp.StatusCode.Should().Be(HttpStatusCode.Created, await c1Resp.Content.ReadAsStringAsync());
        var c1 = (await c1Resp.Content.ReadFromJsonAsync<CorrespondenceDetailDto>())!;

        // 2. M2-B01: Attempt failing create (duplicate/non-primary InitialRoutings -> 422) -> must NOT consume sequence number!
        var failCreate = await chairClient.PostAsJsonAsync("/api/correspondences", new CreateCorrespondenceCommand(
            CorrespondenceDirection.Inbound, "خطاب", "جهة خارجية", "وارد فاشل التحقق",
            null, null, null, null, null,
            PriorityLevel.Normal, SecrecyLevel.Public,
            chairSess.User.DepartmentId, null, null, null, true,
            InitialRoutings:
            [
                new InitialRoutingTargetInput(chairSess.User.DepartmentId, null, null, false, RoutingActionType.Forward, "بلا جهة أساسية", 2)
            ]));
        failCreate.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);

        // 3. Register second inbound -> sequence number MUST be c1.SequenceNumber + 1 (ZERO GAP!)
        var c2Resp = await chairClient.PostAsJsonAsync("/api/correspondences", new CreateCorrespondenceCommand(
            CorrespondenceDirection.Inbound, "خطاب", "جهة خارجية", "وارد ثاني — لا فجوة",
            null, null, null, null, null,
            PriorityLevel.Normal, SecrecyLevel.Public,
            chairSess.User.DepartmentId, null, null, null, true));
        c2Resp.StatusCode.Should().Be(HttpStatusCode.Created, await c2Resp.Content.ReadAsStringAsync());
        var c2 = (await c2Resp.Content.ReadFromJsonAsync<CorrespondenceDetailDto>())!;
        c2.SequenceNumber.Should().Be(c1.SequenceNumber + 1, "validation failure must NOT consume a SQL sequence number");

        // 4. M2-W01: Linked outbound reply preserves RelatedCorrespondenceId & creates CorrespondenceLink
        var replyResp = await chairClient.PostAsJsonAsync("/api/correspondences", new CreateCorrespondenceCommand(
            CorrespondenceDirection.Outbound, "خطاب", "جهة خارجية", $"رد على: {c1.Subject}",
            null, null, null, null, null,
            PriorityLevel.Normal, SecrecyLevel.Public,
            chairSess.User.DepartmentId, null, null, null, false,
            RelatedCorrespondenceId: c1.Id));
        replyResp.StatusCode.Should().Be(HttpStatusCode.Created, await replyResp.Content.ReadAsStringAsync());
        var reply = (await replyResp.Content.ReadFromJsonAsync<CorrespondenceDetailDto>())!;
        reply.RelatedCorrespondenceId.Should().Be(c1.Id);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TarasolDbContext>();
            var linkExists = await db.CorrespondenceLinks.AnyAsync(l => l.SourceCorrespondenceId == reply.Id && l.TargetCorrespondenceId == c1.Id);
            linkExists.Should().BeTrue();
        }

        // 5. M2-B08: MarkDelivered transitions status to Delivered
        (await chairClient.PostAsync($"/api/correspondences/{reply.Id}/deliver", null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var replyAfterDeliver = await chairClient.GetFromJsonAsync<CorrespondenceDetailDto>($"/api/correspondences/{reply.Id}");
        replyAfterDeliver!.Status.Should().Be(CorrespondenceStatus.Delivered);

        // 6. M2-B04: Unlock logs reasonAr in History
        (await chairClient.PostAsJsonAsync($"/api/correspondences/{c1.Id}/lock", new { reasonAr = "مراجعة قانونية" })).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await chairClient.PostAsJsonAsync($"/api/correspondences/{c1.Id}/unlock", new { reasonAr = "انتهت المراجعة القانونية" })).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var c1After = await chairClient.GetFromJsonAsync<CorrespondenceDetailDto>($"/api/correspondences/{c1.Id}");
        c1After!.History.Should().Contain(h => h.EventType == "Unlock" && h.DescriptionAr.Contains("انتهت المراجعة القانونية"));

        // 7. M2-B10: AddNote returns 201 Created
        var noteResp = await chairClient.PostAsJsonAsync($"/api/correspondences/{c1.Id}/notes", new { noteText = "ملاحظة موثقة", isConfidential = false, isOfficialDecision = false });
        noteResp.StatusCode.Should().Be(HttpStatusCode.Created);

        // 8. A5 receipt voucher (RPT-22) generates valid single-page PDF
        var voucherResp = await chairClient.PostAsJsonAsync("/api/reports/RPT-22/generate?format=1", new { correspondenceId = c1.Id });
        voucherResp.StatusCode.Should().Be(HttpStatusCode.OK, await voucherResp.Content.ReadAsStringAsync());
        var pdfBytes = await voucherResp.Content.ReadAsByteArrayAsync();
        pdfBytes.Take(4).Should().BeEquivalentTo("%PDF"u8.ToArray());
        if (OperatingSystem.IsWindows())
        {
            PDFtoImage.Conversion.GetPageCount(pdfBytes).Should().Be(1, "A5 receipt voucher must be exactly 1 page");
        }
    }
}
