using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SkiaSharp;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Application.Features.Correspondences;
using Tarasol.Domain.Enums;
using Tarasol.Domain.Exceptions;
using Tarasol.Domain.Services;
using Tarasol.Infrastructure.Persistence;
using Xunit;

namespace Tarasol.Integration.Tests;

[Collection("Phase5ApiCollection")]
public sealed class Phase3AttachmentsArchiveTests
{
    private readonly Phase5ApiWebAppFactory _factory;

    public Phase3AttachmentsArchiveTests(Phase5ApiWebAppFactory factory)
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
            deviceName = "Phase3Test"
        });
        resp.StatusCode.Should().Be(HttpStatusCode.OK, await resp.Content.ReadAsStringAsync());
        var body = (await resp.Content.ReadFromJsonAsync<AuthLoginResponse>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body.AccessToken);
        return (client, body);
    }

    private static byte[] CreateValidPngBytes()
    {
        using var bmp = new SKBitmap(60, 40);
        using var canvas = new SKCanvas(bmp);
        canvas.Clear(SKColors.Teal);
        using var img = SKImage.FromBitmap(bmp);
        using var data = img.Encode(SKEncodedImageFormat.Png, 90);
        return data.ToArray();
    }

    [Fact]
    public async Task ForensicWatermark_Never_Leaks_Unstamped_Corrupt_Image_Or_Fake_Blank_Pdf()
    {
        using var scope = _factory.Services.CreateScope();
        var wm = scope.ServiceProvider.GetRequiredService<IForensicWatermarkService>();

        // M4-S04: corrupt image bytes with image/png must throw instead of returning raw bytes
        var badImage = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x01, 0x02, 0x03, 0x04 };
        var actImg = () => wm.StampAttachmentAsync(badImage, "bad.png", "image/png", "ABC", "EVT1", "TR-2345-2", "اسم", "1448-07-08");
        await actImg.Should().ThrowAsync<DomainRuleException>()
            .Where(e => e.RuleCode == "BR-WATERMARK-FAILED");

        // M4-B02: corrupt PDF bytes must throw instead of substituting a blank page
        var badPdf = "%PDF-1.4\nCORRUPTED_DATA"u8.ToArray();
        var actPdf = () => wm.StampAttachmentAsync(badPdf, "bad.pdf", "application/pdf", "ABC", "EVT2", "TR-2345-2", "اسم", "1448-07-08");
        await actPdf.Should().ThrowAsync<DomainRuleException>()
            .Where(e => e.RuleCode == "BR-WATERMARK-FAILED");

        // M4-B05: MinimalFooterForExternalOfficial produces minimal stamp without full name
        var policy = new DlpWatermarkPolicyDto("MinimalFooterForExternalOfficial", 0.14, "4x6", 4, 6);
        wm.FormatUserStampText("TR-2345-2", "فلان الفلاني", "1448-07-08", "EVT3", policy)
            .Should().Be("REF:TR-2345-2 · 1448-07-08");
    }

    [Fact]
    public async Task Phase3_Archive_Guards_InvalidMode_ClientHost_ImmutableUpload_And_TamperAlertJson()
    {
        var (chairClient, chairSess) = await LoginAsync("chairman");

        // Create correspondence
        var createResp = await chairClient.PostAsJsonAsync("/api/correspondences", new CreateCorrespondenceCommand(
            CorrespondenceDirection.Internal, "مذكرة", "داخلي", "اختبار المرحلة الثالثة — المرفقات والأرشيف",
            null, null, null, null, null, PriorityLevel.Normal, SecrecyLevel.Public,
            chairSess.User.DepartmentId, null, null, 3, false));
        createResp.StatusCode.Should().Be(HttpStatusCode.Created, await createResp.Content.ReadAsStringAsync());
        var corr = (await createResp.Content.ReadFromJsonAsync<CorrespondenceDetailDto>())!;

        // Upload valid PNG attachment
        var pngBytes = CreateValidPngBytes();
        using var form = new MultipartFormDataContent();
        var fileContent = new ByteArrayContent(pngBytes);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        form.Add(fileContent, "file", "scan.png");
        var uploadResp = await chairClient.PostAsync($"/api/attachments/correspondences/{corr.Id}", form);
        uploadResp.StatusCode.Should().Be(HttpStatusCode.Created, await uploadResp.Content.ReadAsStringAsync());
        var uploaded = await uploadResp.Content.ReadFromJsonAsync<JsonElement>();
        var attId = uploaded.GetProperty("id").GetGuid();

        // M4-S06: Invalid mode rejected + client host recorded clearly
        var badModeResp = await chairClient.GetAsync($"/api/attachments/{attId}/download?mode=hacked");
        badModeResp.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);

        using var dlReq = new HttpRequestMessage(HttpMethod.Get, $"/api/attachments/{attId}/download?mode=DownloadStamped");
        dlReq.Headers.Add("X-Tarasol-Client-Host", "WS-CLERK-07");
        var dlResp = await chairClient.SendAsync(dlReq);
        dlResp.StatusCode.Should().Be(HttpStatusCode.OK);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TarasolDbContext>();
            var log = await db.AttachmentAccessLogs.AsNoTracking()
                .Where(l => l.AttachmentId == attId)
                .OrderByDescending(l => l.OccurredAtUtc)
                .FirstOrDefaultAsync();
            log.Should().NotBeNull();
            log!.MachineName.Should().Be("client:WS-CLERK-07");
        }

        // M4-B06: Archive box with capacity 1, empty file code rejected, dup archive rejected, capacity overflow rejected
        var boxResp = await chairClient.PostAsJsonAsync("/api/archive/boxes", new
        {
            boxNumber = $"P3-BOX-{Guid.NewGuid().ToString("N")[..6]}",
            titleAr = "صندوق اختبار السعة",
            hijriYear = (short)1448,
            departmentId = chairSess.User.DepartmentId,
            shelfLocation = "A-1",
            aisleCode = (string?)null,
            rackCode = (string?)null,
            capacity = 1,
            retentionYears = 10
        });
        boxResp.StatusCode.Should().Be(HttpStatusCode.OK, await boxResp.Content.ReadAsStringAsync());
        var boxId = (await boxResp.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        var emptyCodeResp = await chairClient.PostAsJsonAsync("/api/archive/assign", new
        {
            correspondenceId = corr.Id,
            archiveBoxId = boxId,
            fileCode = "",
            notes = "test"
        });
        emptyCodeResp.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);

        var assignOk = await chairClient.PostAsJsonAsync("/api/archive/assign", new
        {
            correspondenceId = corr.Id,
            archiveBoxId = boxId,
            fileCode = "F-P3-001",
            notes = "أرشفة أولى"
        });
        assignOk.StatusCode.Should().Be(HttpStatusCode.NoContent, await assignOk.Content.ReadAsStringAsync());

        // Duplicate archive must return 422 BR-ARCHIVE-DUP (not 500)
        var assignDup = await chairClient.PostAsJsonAsync("/api/archive/assign", new
        {
            correspondenceId = corr.Id,
            archiveBoxId = boxId,
            fileCode = "F-P3-002",
            notes = "مكررة"
        });
        assignDup.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await assignDup.Content.ReadAsStringAsync()).Should().Contain("BR-ARCHIVE-DUP");

        // M4-S07: Upload on Archived correspondence must be blocked
        using var form2 = new MultipartFormDataContent();
        var fc2 = new ByteArrayContent(pngBytes);
        fc2.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        form2.Add(fc2, "file", "after_archive.png");
        var blockedUpload = await chairClient.PostAsync($"/api/attachments/correspondences/{corr.Id}", form2);
        blockedUpload.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await blockedUpload.Content.ReadAsStringAsync()).Should().Contain("BR-ARCHIVE-IMMUTABLE");

        // Delete attachment on Archived correspondence must be blocked
        var blockedDelete = await chairClient.DeleteAsync($"/api/attachments/{attId}");
        blockedDelete.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);

        // M4-S08: Missing auxiliary vault file writes VALID JSON TamperAlert in AuditLogs
        using (var scope = _factory.Services.CreateScope())
        {
            var vault = scope.ServiceProvider.GetRequiredService<IFileVaultService>();
            var act = () => vault.ReadAuxiliaryDecryptedAsync("sigs/missing_file_test.trsv", "DEADBEEF");
            await act.Should().ThrowAsync<DomainRuleException>();

            var db = scope.ServiceProvider.GetRequiredService<TarasolDbContext>();
            var alert = await db.AuditLogs.AsNoTracking()
                .Where(a => a.ActionType == "TamperAlert" && a.NewValuesJson != null && a.NewValuesJson.Contains("missing_file_test.trsv"))
                .FirstOrDefaultAsync();
            alert.Should().NotBeNull();
            var parsed = JsonDocument.Parse(alert!.NewValuesJson!);
            parsed.RootElement.GetProperty("path").GetString().Should().Be("sigs/missing_file_test.trsv");
        }

        // M4-S13: Trace code format sanity
        for (var i = 0; i < 20; i++)
        {
            var code = ForensicTraceCodeGenerator.GenerateUnique();
            ForensicTraceCodeGenerator.IsValidFormat(code).Should().BeTrue();
        }
    }
}
