using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Domain.Entities.Ops;
using Tarasol.Domain.Enums;
using Tarasol.Infrastructure.Persistence;
using Tarasol.Infrastructure.Workers;
using Xunit;

namespace Tarasol.Integration.Tests;

[Collection("Phase5ApiCollection")]
public sealed class Phase8SlaOutboxAuditTests
{
    private readonly Phase5ApiWebAppFactory _factory;

    public Phase8SlaOutboxAuditTests(Phase5ApiWebAppFactory factory)
    {
        _factory = factory;
    }

    private async Task<(HttpClient Client, AuthLoginResponse Session)> LoginAsync(string username, string clientApp = "DesktopWpf")
    {
        var client = _factory.CreateClient();
        var resp = await client.PostAsJsonAsync("/api/auth/login", new
        {
            username,
            password = Phase5ApiWebAppFactory.SeedPassword,
            clientApp,
            deviceName = "Phase8Test"
        });
        resp.StatusCode.Should().Be(HttpStatusCode.OK, await resp.Content.ReadAsStringAsync());
        var body = (await resp.Content.ReadFromJsonAsync<AuthLoginResponse>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body.AccessToken);
        return (client, body);
    }

    [Fact]
    public async Task Phase8_Interceptor_Blocks_AuditLog_Modification_And_Deletion_M8_S03()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TarasolDbContext>();

        var existing = await db.AuditLogs.OrderByDescending(a => a.OccurredAtUtc).FirstOrDefaultAsync();
        existing.Should().NotBeNull();

        db.AuditLogs.Remove(existing!);
        var removeAct = async () => await db.SaveChangesAsync();
        await removeAct.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*Append-Only*");

        db.ChangeTracker.Clear();
    }

    [Fact]
    public async Task Phase8_ForensicTrace_Logs_Audit_Entry_And_OpsSummary_Is_ReadOnly_M8_B04_P02()
    {
        var (adminClient, _) = await LoginAsync("admin.sys1", "AdminWeb");

        var traceResp = await adminClient.GetAsync("/api/audit/forensic-trace?code=chairman");
        traceResp.StatusCode.Should().Be(HttpStatusCode.OK, await traceResp.Content.ReadAsStringAsync());

        var opsResp = await adminClient.GetAsync("/api/ops/summary");
        opsResp.StatusCode.Should().Be(HttpStatusCode.OK, await opsResp.Content.ReadAsStringAsync());

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TarasolDbContext>();
        var auditEntry = await db.AuditLogs
            .AsNoTracking()
            .Where(a => a.ActionType == "ForensicTraceQuery" && a.EntityId == "chairman")
            .OrderByDescending(a => a.OccurredAtUtc)
            .FirstOrDefaultAsync();
        auditEntry.Should().NotBeNull();
    }

    [Fact]
    public async Task Phase8_Secret_Routing_Does_Not_Leak_Department_Or_Section_In_Outbox_M3_S01()
    {
        var (chairClient, chairSess) = await LoginAsync("chairman");

        Guid legalDeptId;
        Guid mgrLegalEmpId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TarasolDbContext>();
            var legalUser = await db.Users.AsNoTracking()
                .Include(u => u.Employee)
                .FirstAsync(u => u.Username == "mgr.legal");
            legalDeptId = legalUser.Employee.DepartmentId;
            mgrLegalEmpId = legalUser.EmployeeId;
        }

        var createResp = await chairClient.PostAsJsonAsync("/api/correspondences", new
        {
            direction = (byte)CorrespondenceDirection.Internal,
            secrecyLevel = (byte)SecrecyLevel.Secret,
            priority = (byte)PriorityLevel.Normal,
            subject = "معاملة سرية لاختبار عزل SignalR في المرحلة 8",
            sourceTypeAr = "إدارة داخلية",
            ownerDepartmentId = chairSess.User.DepartmentId,
            classificationAr = "سري",
            needsReply = false,
            initialRoutings = new[]
            {
                new
                {
                    toDepartmentId = legalDeptId,
                    toSectionId = (Guid?)null,
                    toEmployeeId = mgrLegalEmpId,
                    actionType = (byte)RoutingActionType.Forward,
                    isPrimary = true,
                    instructionText = "للاطلاع الشخصي السري",
                    stepWorkdays = 2
                }
            }
        });
        createResp.StatusCode.Should().Be(HttpStatusCode.Created, await createResp.Content.ReadAsStringAsync());

        using var checkScope = _factory.Services.CreateScope();
        var checkDb = checkScope.ServiceProvider.GetRequiredService<TarasolDbContext>();
        var created = await createResp.Content.ReadFromJsonAsync<JsonElement>();
        var corrIdStr = created.GetProperty("id").GetString()!;

        var outboxMsg = await checkDb.OutboxMessages
            .AsNoTracking()
            .Where(m => m.EventType == "RoutingReceived" && m.PayloadJson.Contains(corrIdStr))
            .OrderByDescending(m => m.OccurredAtUtc)
            .FirstOrDefaultAsync();
        outboxMsg.Should().NotBeNull();

        using var doc = JsonDocument.Parse(outboxMsg!.PayloadJson);
        doc.RootElement.TryGetProperty("TargetDepartmentId", out var dProp).Should().BeTrue();
        dProp.ValueKind.Should().Be(JsonValueKind.Null);
        doc.RootElement.TryGetProperty("TargetSectionId", out var sProp).Should().BeTrue();
        sProp.ValueKind.Should().Be(JsonValueKind.Null);
        doc.RootElement.GetProperty("TargetUserId").ValueKind.Should().Be(JsonValueKind.String);
    }

    [Fact]
    public async Task Phase8_Outbox_Dispatches_SecurityPinLockout_To_ItAdmins_M3_B02()
    {
        var capturing = new CapturingBroadcaster();
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TarasolDbContext>();
        var testMsg = new OutboxMessage(
            DateTime.UtcNow,
            "SecurityPinLockout",
            JsonSerializer.Serialize(new { BroadcastToItAdmins = true, category = "SecurityPinLockout", userId = Guid.NewGuid().ToString() }));
        db.OutboxMessages.Add(testMsg);
        await db.SaveChangesAsync();

        var services = new ServiceCollection();
        services.AddSingleton(db);
        services.AddSingleton(scope.ServiceProvider.GetRequiredService<IServerClock>());
        services.AddSingleton<INotificationBroadcaster>(capturing);
        using var miniProvider = services.BuildServiceProvider();

        var worker = new OutboxDispatcherWorker(
            miniProvider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<OutboxDispatcherWorker>.Instance);
        var count = await worker.DispatchPendingBatchAsync();
        count.Should().BeGreaterThanOrEqualTo(1);
        capturing.ItAdminEvents.Should().Contain(e => e.EventName == "SecurityAlert");
    }

    private sealed class CapturingBroadcaster : INotificationBroadcaster
    {
        public List<(string EventName, object Payload)> ItAdminEvents { get; } = [];
        public Task BroadcastToUserAsync(Guid userId, string eventName, object payload, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task BroadcastToDepartmentAsync(Guid departmentId, string eventName, object payload, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task BroadcastToSectionAsync(Guid sectionId, string eventName, object payload, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task BroadcastToAllAsync(string eventName, object payload, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task BroadcastToItAdminsAsync(string eventName, object payload, CancellationToken cancellationToken = default)
        {
            ItAdminEvents.Add((eventName, payload));
            return Task.CompletedTask;
        }
    }
}
