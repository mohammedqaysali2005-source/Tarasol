using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Application.Features.Correspondences;
using Tarasol.Application.Features.Routings;
using Tarasol.Domain.Enums;
using Tarasol.Infrastructure.Persistence;
using Xunit;

namespace Tarasol.Integration.Tests;

[Collection("Phase5ApiCollection")]
public sealed class Phase2RoutingRemediationTests
{
    private readonly Phase5ApiWebAppFactory _factory;

    public Phase2RoutingRemediationTests(Phase5ApiWebAppFactory factory)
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
            deviceName = "SingleHolderRouteTest"
        });
        resp.StatusCode.Should().Be(HttpStatusCode.OK, await resp.Content.ReadAsStringAsync());
        var body = (await resp.Content.ReadFromJsonAsync<AuthLoginResponse>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body.AccessToken);
        return (client, body);
    }

    [Fact]
    public async Task ExclusiveTransfer_StripsSenderRights_ReturnRestoresExactSender_And_TimelineReflectsAll()
    {
        var (chairClient, chairSess) = await LoginAsync("chairman");
        var (mgrAdmClient, mgrAdmSess) = await LoginAsync("mgr.admin");
        var (mgrLegClient, mgrLegSess) = await LoginAsync("mgr.legal");

        var createResp = await chairClient.PostAsJsonAsync("/api/correspondences", new CreateCorrespondenceCommand(
            CorrespondenceDirection.Internal, "مذكرة", "داخلي",
            "اختبار المسؤولية الواحدة والإرجاع", null, null, null, null, null,
            PriorityLevel.Important, SecrecyLevel.Public,
            chairSess.User.DepartmentId, null, null, 3, true,
            InitialRoutings:
            [
                new InitialRoutingTargetInput(mgrAdmSess.User.DepartmentId, null, mgrAdmSess.User.EmployeeId, true, RoutingActionType.Forward, "للدراسة والتصرف", 2)
            ]));
        createResp.StatusCode.Should().Be(HttpStatusCode.Created, await createResp.Content.ReadAsStringAsync());
        var corr = (await createResp.Content.ReadFromJsonAsync<CorrespondenceDetailDto>())!;
        var firstRoutingId = corr.Routings.Single().Id;

        // 1. Sender (chairman) IMMEDIATELY lost responsibility -> cannot route, note, extend, or archive!
        var chairTryRoute = await chairClient.PostAsJsonAsync("/api/routings/batch", new CreateRoutingBatchCommand(
            corr.Id,
            [new RoutingTargetRequest(mgrLegSess.User.DepartmentId, null, mgrLegSess.User.EmployeeId, true, RoutingActionType.Forward, "محاولة مرفوضة", 2)],
            RoutingMode.ExclusiveTransfer));
        chairTryRoute.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var chairTryNote = await chairClient.PostAsJsonAsync($"/api/correspondences/{corr.Id}/notes", new { noteText = "ملاحظة مرفوضة", isConfidential = false, isOfficialDecision = false });
        chairTryNote.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var chairTryArchive = await chairClient.PostAsync($"/api/correspondences/{corr.Id}/archive-electronic", null);
        chairTryArchive.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // 2. Non-recipient (mgr.legal) cannot access or receive (404 hidden via RLS or 403)
        (await mgrLegClient.PostAsync($"/api/routings/{firstRoutingId}/receive", null))
            .StatusCode.Should().BeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.NotFound);

        // 3. Recipient (mgr.admin) receives & returns to exact sender (chairman)
        (await mgrAdmClient.PostAsync($"/api/routings/{firstRoutingId}/receive", null))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await mgrAdmClient.PostAsJsonAsync($"/api/routings/{firstRoutingId}/return", new { reasonAr = "غير من اختصاص الشؤون الإدارية" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        // 4. mgr.admin now lost responsibility; chairman regained primary responsibility!
        (await mgrAdmClient.PostAsync($"/api/correspondences/{corr.Id}/archive-electronic", null))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var timeline = await chairClient.GetFromJsonAsync<CorrespondenceTimelineDto>($"/api/correspondences/{corr.Id}/timeline");
        timeline.Should().NotBeNull();
        timeline!.CanActAsHolder.Should().BeTrue();
        timeline.Steps.Should().HaveCount(2);
        timeline.Steps.Last().RoutingMode.Should().Be(RoutingMode.ReturnToSender);

        // 5. Chairman archives electronically after return -> Archived
        (await chairClient.PostAsync($"/api/correspondences/{corr.Id}/archive-electronic", null))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task SharedNeedsReply_And_SharedForInfo_And_RoutingRules_And_MissingManager_EnforcedOnServer()
    {
        var (chairClient, chairSess) = await LoginAsync("chairman");
        var (mgrAdmClient, mgrAdmSess) = await LoginAsync("mgr.admin");
        var (mgrLegClient, mgrLegSess) = await LoginAsync("mgr.legal");

        // --- A. SharedNeedsReply blocks sender until ALL reply, then auto-returns ---
        var c1 = await (await chairClient.PostAsJsonAsync("/api/correspondences", new CreateCorrespondenceCommand(
            CorrespondenceDirection.Internal, "مذكرة", "داخلي", "إحالة مشتركة تحتاج رداً",
            null, null, null, null, null, PriorityLevel.Important, SecrecyLevel.Public,
            chairSess.User.DepartmentId, null, null, 3, true))).Content.ReadFromJsonAsync<CorrespondenceDetailDto>();

        var sharedReplyResp = await chairClient.PostAsJsonAsync("/api/routings/batch", new CreateRoutingBatchCommand(
            c1!.Id,
            [
                new RoutingTargetRequest(mgrAdmSess.User.DepartmentId, null, mgrAdmSess.User.EmployeeId, true, RoutingActionType.ReferForOpinion, "أفيدونا إدارياً", 2),
                new RoutingTargetRequest(mgrLegSess.User.DepartmentId, null, mgrLegSess.User.EmployeeId, true, RoutingActionType.ReferForOpinion, "أفيدونا قانونياً", 2)
            ],
            RoutingMode.SharedNeedsReply));
        sharedReplyResp.StatusCode.Should().Be(HttpStatusCode.OK, await sharedReplyResp.Content.ReadAsStringAsync());
        var replyIds = (await sharedReplyResp.Content.ReadFromJsonAsync<List<Guid>>())!;

        // Sender cannot act during wait
        (await chairClient.PostAsync($"/api/correspondences/{c1.Id}/archive-electronic", null))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // First reply arrives -> still waiting!
        (await mgrAdmClient.PostAsJsonAsync($"/api/routings/{replyIds[0]}/reply", new { replyText = "تمت الموافقة الإدارية" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await chairClient.PostAsync($"/api/correspondences/{c1.Id}/archive-electronic", null))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // Second reply arrives -> auto-returns to chairman!
        (await mgrLegClient.PostAsJsonAsync($"/api/routings/{replyIds[1]}/reply", new { replyText = "الرأي القانوني موافق" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        var tl1 = await chairClient.GetFromJsonAsync<CorrespondenceTimelineDto>($"/api/correspondences/{c1.Id}/timeline");
        tl1!.CanActAsHolder.Should().BeTrue();
        tl1.Steps.Should().OnlyContain(s => s.ReplyText != null);

        // --- B. SharedForInfo: read-only, sender loses rights, auto-archives when ALL archive copies ---
        var c2 = await (await chairClient.PostAsJsonAsync("/api/correspondences", new CreateCorrespondenceCommand(
            CorrespondenceDirection.Internal, "تعميم", "داخلي", "تعميم مشترك للاطلاع",
            null, null, null, null, null, PriorityLevel.Normal, SecrecyLevel.Public,
            chairSess.User.DepartmentId, null, null, 3, false))).Content.ReadFromJsonAsync<CorrespondenceDetailDto>();

        var infoResp = await chairClient.PostAsJsonAsync("/api/routings/batch", new CreateRoutingBatchCommand(
            c2!.Id,
            [
                new RoutingTargetRequest(mgrAdmSess.User.DepartmentId, null, mgrAdmSess.User.EmployeeId, false, RoutingActionType.CcCopy, "للاطلاع", 2),
                new RoutingTargetRequest(mgrLegSess.User.DepartmentId, null, mgrLegSess.User.EmployeeId, false, RoutingActionType.CcCopy, "للاطلاع", 2)
            ],
            RoutingMode.SharedForInfo));
        infoResp.StatusCode.Should().Be(HttpStatusCode.OK, await infoResp.Content.ReadAsStringAsync());
        var infoIds = (await infoResp.Content.ReadFromJsonAsync<List<Guid>>())!;

        // Sender lost responsibility immediately
        (await chairClient.PostAsync($"/api/correspondences/{c2.Id}/archive-electronic", null))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // Info recipient cannot reply or return
        (await mgrAdmClient.PostAsJsonAsync($"/api/routings/{infoIds[0]}/reply", new { replyText = "لا يجوز" }))
            .StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);

        // Archive first copy -> still open
        (await mgrAdmClient.PostAsync($"/api/routings/{infoIds[0]}/archive-copy", null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var midState = await chairClient.GetFromJsonAsync<CorrespondenceDetailDto>($"/api/correspondences/{c2.Id}");
        midState!.Status.Should().NotBe(CorrespondenceStatus.Archived);

        // Archive second copy -> AUTO-ARCHIVED!
        (await mgrLegClient.PostAsync($"/api/routings/{infoIds[1]}/archive-copy", null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var finalState = await chairClient.GetFromJsonAsync<CorrespondenceDetailDto>($"/api/correspondences/{c2.Id}");
        finalState!.Status.Should().Be(CorrespondenceStatus.Archived);

        // --- C. Missing manager when routing to dept without explicit employee -> 422 BR-NO-MANAGER ---
        Guid deptNoMgrId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TarasolDbContext>();
            var emptyDept = new Domain.Entities.Iam.Department("NOMGR-TST", "إدارة بلا مدير للاختبار", null, 99, DateTime.UtcNow);
            db.Departments.Add(emptyDept);
            await db.SaveChangesAsync();
            deptNoMgrId = emptyDept.Id;
        }

        var c3 = await (await chairClient.PostAsJsonAsync("/api/correspondences", new CreateCorrespondenceCommand(
            CorrespondenceDirection.Internal, "مذكرة", "داخلي", "اختبار غياب المدير",
            null, null, null, null, null, PriorityLevel.Normal, SecrecyLevel.Public,
            chairSess.User.DepartmentId, null, null, 2, false))).Content.ReadFromJsonAsync<CorrespondenceDetailDto>();

        var noMgrResp = await chairClient.PostAsJsonAsync("/api/routings/batch", new CreateRoutingBatchCommand(
            c3!.Id,
            [new RoutingTargetRequest(deptNoMgrId, null, null, true, RoutingActionType.Forward, "تجربة", 2)],
            RoutingMode.ExclusiveTransfer));
        noMgrResp.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await noMgrResp.Content.ReadAsStringAsync()).Should().Contain("BR-NO-MANAGER");
    }
}
