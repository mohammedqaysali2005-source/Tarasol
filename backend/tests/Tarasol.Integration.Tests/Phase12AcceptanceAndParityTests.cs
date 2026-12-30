using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using FluentAssertions;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Application.Features.Correspondences;
using Tarasol.Domain.Enums;
using Xunit;

namespace Tarasol.Integration.Tests;

[Collection("Phase5ApiCollection")]
public sealed class Phase12AcceptanceAndParityTests
{
    private readonly Phase5ApiWebAppFactory _factory;

    public Phase12AcceptanceAndParityTests(Phase5ApiWebAppFactory factory)
    {
        _factory = factory;
    }

    private static string LocateTarasolRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && (!Directory.Exists(Path.Combine(dir.FullName, "backend")) || !Directory.Exists(Path.Combine(dir.FullName, "frontend"))))
        {
            dir = dir.Parent;
        }
        dir.Should().NotBeNull("Tarasol root directory must exist");
        return dir!.FullName;
    }

    private async Task<(HttpClient Client, AuthLoginResponse Session)> LoginAsync(string username)
    {
        var client = _factory.CreateClient();
        var resp = await client.PostAsJsonAsync("/api/auth/login", new AuthLoginRequest(username, Phase5ApiWebAppFactory.SeedPassword, "DesktopWpf", "Phase12QA"));
        resp.StatusCode.Should().Be(HttpStatusCode.OK);
        var auth = (await resp.Content.ReadFromJsonAsync<AuthLoginResponse>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        return (client, auth);
    }

    [Fact]
    public void ContractParity_WpfClient_And_AdminPortal_Match_OpenApi_Spec()
    {
        var root = LocateTarasolRoot();
        var openApiPath = Path.Combine(root, "contracts", "openapi.json");
        File.Exists(openApiPath).Should().BeTrue();

        using var doc = JsonDocument.Parse(File.ReadAllText(openApiPath));
        var specPaths = doc.RootElement.GetProperty("paths").EnumerateObject()
            .Select(p => Regex.Replace(p.Name, @"\{[^}]+\}", "{}"))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        specPaths.Count.Should().BeGreaterThanOrEqualTo(72);

        // 1. Check all endpoints in WPF TarasolApiClient.cs
        var wpfClientPath = Path.Combine(root, "frontend", "src", "Tarasol.Desktop.Wpf", "Services", "TarasolApiClient.cs");
        var wpfSource = File.ReadAllText(wpfClientPath);
        var wpfRoutes = Regex.Matches(wpfSource, @"""(/api/[^""?\r\n]+)")
            .Select(m => NormalizeCodeRoute(m.Groups[1].Value))
            .Distinct()
            .ToList();

        wpfRoutes.Should().NotBeEmpty();
        foreach (var route in wpfRoutes)
        {
            specPaths.Should().Contain(route, $"WPF route {route} must match exported contracts/openapi.json");
        }

        // 2. Check all endpoints in Admin Portal TypeScript files
        var adminSrcDir = Path.Combine(root, "admin-panel", "src");
        var adminFiles = Directory.GetFiles(adminSrcDir, "*.ts*", SearchOption.AllDirectories)
            .Where(f => !f.EndsWith("schema.d.ts", StringComparison.OrdinalIgnoreCase));

        var adminRoutes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in adminFiles)
        {
            var src = File.ReadAllText(file);
            foreach (Match m in Regex.Matches(src, @"[""`](/api/[^""`?\r\n]+)"))
            {
                adminRoutes.Add(NormalizeCodeRoute(m.Groups[1].Value));
            }
        }

        adminRoutes.Should().NotBeEmpty();
        foreach (var route in adminRoutes)
        {
            specPaths.Should().Contain(route, $"Admin portal route {route} must match exported contracts/openapi.json");
        }
    }

    [Fact]
    public void Clients_Contain_Zero_Mock_Seeds_External_Fonts_Or_LocalStorage()
    {
        var root = LocateTarasolRoot();
        var forbiddenPatterns = new[]
        {
            "fonts.googleapis",
            "fonts.gstatic",
            "__l5e",
            "lovable",
            "localStorage",
            "admin-seed",
            "نموذج تصميمي",
            "بيانات نموذجية"
        };

        var adminFiles = Directory.GetFiles(Path.Combine(root, "admin-panel", "src"), "*.*", SearchOption.AllDirectories)
            .Where(f => (f.EndsWith(".ts") || f.EndsWith(".tsx") || f.EndsWith(".css"))
                        && !f.EndsWith("schema.d.ts", StringComparison.OrdinalIgnoreCase)
                        && !f.EndsWith(".test.ts", StringComparison.OrdinalIgnoreCase)
                        && !f.EndsWith(".test.tsx", StringComparison.OrdinalIgnoreCase));

        foreach (var file in adminFiles)
        {
            var text = File.ReadAllText(file);
            foreach (var pat in forbiddenPatterns)
            {
                text.Should().NotContainEquivalentOf(pat, $"file {Path.GetFileName(file)} must be offline & production hardened");
            }
        }
    }

    [Fact]
    public async Task Concurrent_Mixed_Api_Workload_Completes_With_Zero_Failures_And_Low_Latency()
    {
        var (client, session) = await LoginAsync("chairman");
        var sw = Stopwatch.StartNew();

        const int workers = 30;
        var latenciesMs = new long[workers];
        var tasks = Enumerable.Range(0, workers).Select(async idx =>
        {
            var opWatch = Stopwatch.StartNew();
            if (idx % 3 == 0)
            {
                var r = await client.GetAsync("/api/dashboard/summary");
                r.StatusCode.Should().Be(HttpStatusCode.OK);
            }
            else if (idx % 3 == 1)
            {
                var r = await client.GetAsync($"/api/correspondences?search={Uri.EscapeDataString("الاراضى")}&page=1&pageSize=20");
                r.StatusCode.Should().Be(HttpStatusCode.OK);
            }
            else
            {
                var r = await client.PostAsJsonAsync("/api/correspondences", new CreateCorrespondenceCommand(
                    CorrespondenceDirection.Inbound, "خطاب", "خارجي",
                    $"معاملة ضغط متزامنة {idx}", null, "ضغط", null, null, null,
                    PriorityLevel.Normal, SecrecyLevel.Public, session.User.DepartmentId, null, null, 5, true));
                r.StatusCode.Should().Be(HttpStatusCode.Created);
            }
            opWatch.Stop();
            latenciesMs[idx] = opWatch.ElapsedMilliseconds;
        }).ToArray();

        await Task.WhenAll(tasks);
        sw.Stop();

        Array.Sort(latenciesMs);
        var p95 = latenciesMs[(int)Math.Floor(workers * 0.95) - 1];
        p95.Should().BeLessThan(2000, "mixed workload P95 latency should easily beat the 2000ms threshold under concurrent access");
    }

    [Fact]
    public async Task Correspondence_Update_Note_RoutingComplete_Deliver_And_SoftDelete_Lifecycle_Succeeds()
    {
        var (client, session) = await LoginAsync("chairman");

        // 1. Outbound with initial routing target to explicit employee (chairman keeps custody until forwarded or routed to self)
        var createResp = await client.PostAsJsonAsync("/api/correspondences", new CreateCorrespondenceCommand(
            CorrespondenceDirection.Outbound, "معاملة رسمية", "خارجي",
            "صادر شامل لدورة الحياة", "ملخص أولي", "وسوم",
            null, "EXT-LIFECYCLE", null, PriorityLevel.Important, SecrecyLevel.Public,
            session.User.DepartmentId, null, null, 4, true,
            [new InitialRoutingTargetInput(session.User.DepartmentId, null, session.User.EmployeeId, true, RoutingActionType.Forward, "للاعتماد والتسليم", 2)]));
        createResp.StatusCode.Should().Be(HttpStatusCode.Created, await createResp.Content.ReadAsStringAsync());
        var created = (await createResp.Content.ReadFromJsonAsync<CorrespondenceDetailDto>())!;
        created.Routings.Should().HaveCount(1);

        // 2. Metadata update is strictly rejected after save (approved rule: BR-META-IMMUTABLE)
        var updResp = await client.PutAsJsonAsync($"/api/correspondences/{created.Id}", new
        {
            subject = "صادر محدث بعد المراجعة",
            summaryAr = "ملخص محدث",
            searchTags = "محدث",
            classificationAr = "معاملة رسمية",
            priority = PriorityLevel.Urgent,
            secrecyLevel = SecrecyLevel.Public,
            externalEntityId = (Guid?)null,
            externalReferenceNumber = "EXT-UPD",
            externalDocumentDate = (DateOnly?)null,
            needsReply = true
        });
        updResp.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await updResp.Content.ReadAsStringAsync()).Should().Contain("BR-META-IMMUTABLE");

        // 3. Add Note, Receive & Complete routing, Mark Delivered, Check Queue Counts
        var noteResp = await client.PostAsJsonAsync($"/api/correspondences/{created.Id}/notes", new
        {
            noteText = "ملاحظة تنفيذية للاعتماد",
            isConfidential = false,
            isOfficialDecision = true
        });
        noteResp.StatusCode.Should().Be(HttpStatusCode.Created);

        var routingId = created.Routings[0].Id;
        (await client.PostAsync($"/api/routings/{routingId}/receive", null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await client.PostAsJsonAsync($"/api/routings/{routingId}/complete", new { completionNote = "أُنجزت المراجعة" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await client.PostAsync($"/api/correspondences/{created.Id}/deliver", null))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await client.GetAsync("/api/routings/queues")).StatusCode.Should().Be(HttpStatusCode.OK);

        // 4. Create throwaway & verify soft-delete hides it from GET
        var delCreate = await client.PostAsJsonAsync("/api/correspondences", new CreateCorrespondenceCommand(
            CorrespondenceDirection.Internal, "مذكرة", "داخلي",
            "مسودة للحذف المنطقي", null, null, null, null, null,
            PriorityLevel.Normal, SecrecyLevel.Public, session.User.DepartmentId, null, null, 2, false));
        var delCorr = (await delCreate.Content.ReadFromJsonAsync<CorrespondenceDetailDto>())!;
        (await client.DeleteAsync($"/api/correspondences/{delCorr.Id}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await client.GetAsync($"/api/correspondences/{delCorr.Id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    private static string NormalizeCodeRoute(string raw)
    {
        var sb = new System.Text.StringBuilder();
        var depth = 0;
        var prevDollar = false;
        foreach (var ch in raw)
        {
            if (depth == 0)
            {
                if (ch == '$' && !prevDollar)
                {
                    prevDollar = true;
                    continue;
                }
                if (ch == '{')
                {
                    prevDollar = false;
                    depth = 1;
                    sb.Append("{}");
                    continue;
                }
                if (prevDollar)
                {
                    sb.Append('$');
                    prevDollar = false;
                }
                sb.Append(ch);
            }
            else
            {
                if (ch == '{') depth++;
                else if (ch == '}') depth--;
            }
        }
        return sb.ToString();
    }
}
