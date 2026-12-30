using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using SkiaSharp;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Application.Features.Correspondences;
using Tarasol.Domain.Enums;
using Tarasol.Infrastructure.Persistence;
using Tarasol.Infrastructure.Reporting;
using Xunit;

namespace Tarasol.Integration.Tests;

public sealed class Phase05PkiWebAppFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public static readonly string ConnStr = IntegrationTestDatabase.CreateConnectionString("Phase05Pki");

    public string VaultRoot { get; } = Path.Combine(Path.GetTempPath(), $"TarasolP05Vault_{Guid.NewGuid():N}");
    public string StagingRoot { get; } = Path.Combine(Path.GetTempPath(), $"TarasolP05Staging_{Guid.NewGuid():N}");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("IntegrationTesting");
        builder.UseSetting("ConnectionStrings:DefaultConnection", ConnStr);
        builder.UseSetting("Database:AutoInitializeOnStartup", "false");
        builder.UseSetting("Jwt:Issuer", "Tarasol.Api");
        builder.UseSetting("Jwt:Audience", "Tarasol.Clients");
        builder.UseSetting("Jwt:SigningKey", "Tarasol_Phase05_Test_SigningKey_AtLeast32Bytes_2026!!");
        builder.UseSetting("Security:QrHmacSecret", "Tarasol_Phase05_Qr_Hmac_Secret_Key_2026");
        builder.UseSetting("Vault:RootPath", VaultRoot);
        builder.UseSetting("Vault:StagingRootPath", StagingRoot);
    }

    public async Task InitializeAsync()
    {
        Directory.CreateDirectory(VaultRoot);
        Directory.CreateDirectory(StagingRoot);
        await DropDbAsync();
        using var scope = Services.CreateScope();
        await SqlDatabaseBootstrap.EnsureDatabaseInitializedAsync(scope.ServiceProvider, seedDemoData: false);
    }

    public new async Task DisposeAsync()
    {
        await DropDbAsync();
        if (Directory.Exists(VaultRoot)) Directory.Delete(VaultRoot, true);
        if (Directory.Exists(StagingRoot)) Directory.Delete(StagingRoot, true);
        await base.DisposeAsync();
    }

    private static async Task DropDbAsync()
    {
        await IntegrationTestDatabase.DropDatabaseAsync(ConnStr);
    }
}

public sealed class Phase05PkiSignatureTests : IClassFixture<Phase05PkiWebAppFactory>
{
    private readonly Phase05PkiWebAppFactory _factory;

    public Phase05PkiSignatureTests(Phase05PkiWebAppFactory factory)
    {
        _factory = factory;
    }

    private sealed record IdCodeResp(Guid Id, string Code);
    private sealed record IdNameResp(Guid Id, string NameAr);
    private sealed record CreatedUserResp(Guid Id, string Username);
    private sealed record UploadAttResp(Guid Id, string OriginalFileName, string Sha256Hash, long SizeBytes);

    [Fact]
    public async Task EndToEnd_PKI_Provision_Sign_TamperDetect_Delegation_Lockout_And_Revocation_Should_Pass()
    {
        var adminClient = _factory.CreateClient();
        var mgrClient = _factory.CreateClient();
        var deputyClient = _factory.CreateClient();

        // 1. Bootstrap authority
        var initResp = await adminClient.PostAsJsonAsync("/api/setup/initialize", new
        {
            authorityNameAr = "الجهة التجريبية — اختبار التوقيع",
            authorityShortNameAr = "جهة-PKI",
            countryAr = "منظومة الإدارة الإلكترونية",
            departmentCode = "DEP-EXEC",
            departmentNameAr = "الإدارة العامة للشؤون القانونية",
            adminFullNameAr = "مدير تقنية المعلومات",
            adminEmployeeNumber = "ADM-P05-01",
            adminUsername = "admin_p05",
            adminPassword = "AdminP05#Pass2026!",
            installStarterTemplates = true
        });
        initResp.StatusCode.Should().Be(HttpStatusCode.OK, await initResp.Content.ReadAsStringAsync());

        var adminAuth = await LoginAsync(adminClient, "admin_p05", "AdminP05#Pass2026!", "AdminWeb");
        var depts = await adminClient.GetFromJsonAsync<List<IdNameResp>>("/api/admin/governance/departments");
        var deptId = depts!.First().Id;

        var allPerms = await adminClient.GetFromJsonAsync<List<IdCodeResp>>("/api/admin/roles/permissions");
        var needed = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Inbox.Read", "Correspondence.Read", "Correspondence.Create", "Correspondence.Edit", "Correspondence.Sign", "Directory.Read"
        };
        var permIds = allPerms!.Where(p => needed.Contains(p.Code)).Select(p => p.Id).ToArray();
        permIds.Should().HaveCount(6);

        var roleResp = await adminClient.PostAsJsonAsync("/api/admin/roles", new
        {
            code = "ExecutiveSignerRole",
            nameAr = "قيادي مفوض بالتوقيع",
            descriptionAr = "اختبار التوقيع الإلكتروني",
            defaultRlsScopeLevel = 4,
            defaultMaxClearance = 4,
            isAdminAppRole = false,
            permissionIds = permIds
        });
        roleResp.StatusCode.Should().Be(HttpStatusCode.Created);
        var roleDto = (await roleResp.Content.ReadFromJsonAsync<IdCodeResp>())!;

        // 2. Upload Official Stamp
        OfficialStampDto stamp;
        using (var stampForm = new MultipartFormDataContent())
        {
            stampForm.Add(new StringContent("STAMP-EXEC-01"), "code");
            stampForm.Add(new StringContent("ختم الإدارة العامة القانونية"), "nameAr");
            stampForm.Add(new StringContent(deptId.ToString()), "departmentId");
            var stampBytes = BuildStampPngBytes();
            var fc = new ByteArrayContent(stampBytes);
            fc.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            stampForm.Add(fc, "file", "stamp.png");
            var sResp = await adminClient.PostAsync("/api/admin/signatures/stamps", stampForm);
            sResp.StatusCode.Should().Be(HttpStatusCode.Created, await sResp.Content.ReadAsStringAsync());
            stamp = (await sResp.Content.ReadFromJsonAsync<OfficialStampDto>())!;
        }

        // 3. Provision Manager with Signing Enabled + Visual Signature + Stamp + MustChangeSigningPin
        var mgrUserResp = await adminClient.PostAsJsonAsync("/api/admin/users", new
        {
            employeeNumber = "MGR-P05-01",
            fullNameAr = "أ. خالد محمد اليافعي",
            jobTitleAr = "مدير عام الشؤون القانونية",
            departmentId = deptId,
            username = "mgr_signer",
            initialPassword = "MgrP05#Pass2026!",
            roleTemplateId = roleDto.Id,
            rlsScopeLevel = 4,
            maxClearanceLevel = 4,
            isAdminAppAllowed = false,
            excludeFromInboxes = false,
            allowedHijriYears = new[] { (short)1448 },
            isSigningEnabled = true,
            signingAuthorityLevel = (byte)3,
            printedTitleAr = "مدير عام الشؤون القانونية",
            officialStampId = stamp.Id,
            temporarySigningPin = "123456",
            mustChangeSigningPin = true
        });
        mgrUserResp.StatusCode.Should().Be(HttpStatusCode.Created);
        var mgrUser = (await mgrUserResp.Content.ReadFromJsonAsync<CreatedUserResp>())!;

        using (var cfgForm = new MultipartFormDataContent())
        {
            cfgForm.Add(new StringContent("true"), "isSigningEnabled");
            cfgForm.Add(new StringContent("3"), "signingAuthorityLevel");
            cfgForm.Add(new StringContent("مدير عام الشؤون القانونية"), "printedTitleAr");
            cfgForm.Add(new StringContent(stamp.Id.ToString()), "officialStampId");
            cfgForm.Add(new StringContent("true"), "mustChangeSigningPin");
            var sigImg = new ByteArrayContent(BuildSignaturePngWithWhiteBg());
            sigImg.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            cfgForm.Add(sigImg, "visualSignatureFile", "sig.png");
            var cfgResp = await adminClient.PostAsync($"/api/admin/signatures/users/{mgrUser.Id}/configure", cfgForm);
            cfgResp.StatusCode.Should().Be(HttpStatusCode.NoContent);
        }

        // Manager login & change app password
        await LoginAndChangeAppPasswordAsync(mgrClient, "mgr_signer", "MgrP05#Pass2026!", "MgrP05#Strong99!");

        // Gate check: Blocked from signing while temporary Signing PIN has not been changed
        var blockedSign = await mgrClient.PostAsJsonAsync("/api/signatures/sign-letter", new SignLetterCommand(
            null, null, "الأخوة / الجهة التجريبية", "خطاب تجريبي", "نص الخطاب", null, null, null, null, "123456"));
        blockedSign.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);

        // Change Signing PIN
        var chPin = await mgrClient.PostAsJsonAsync("/api/signatures/me/change-pin", new { currentPin = "123456", newPin = "654321" });
        chPin.StatusCode.Should().Be(HttpStatusCode.NoContent);

        // 4. Test 5 Wrong PIN attempts -> Lockout + Outbox security alert + Admin ResetUnlock
        for (var attempt = 1; attempt <= 5; attempt++)
        {
            var bad = await mgrClient.PostAsJsonAsync("/api/signatures/sign-letter", new SignLetterCommand(
                null, null, "الأخوة / الجهة", "اختبار قفل PIN", "نص", null, null, null, null, "000000"));
            bad.IsSuccessStatusCode.Should().BeFalse();
        }

        // Even correct PIN is now blocked while certificate is Locked
        var lockedTry = await mgrClient.PostAsJsonAsync("/api/signatures/sign-letter", new SignLetterCommand(
            null, null, "الأخوة / الجهة", "اختبار قفل PIN", "نص", null, null, null, null, "654321"));
        lockedTry.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TarasolDbContext>();
            var lockedProfile = await db.UserSignatureProfiles.AsNoTracking().FirstAsync(p => p.UserId == mgrUser.Id);
            lockedProfile.CertificateStatus.Should().Be(SignatureCertificateStatus.Locked);
            var alerts = await db.OutboxMessages.AsNoTracking().Where(o => o.EventType == "SecurityPinLockout").CountAsync();
            alerts.Should().BeGreaterThan(0);
        }

        // Admin resets PIN & unlocks certificate -> Manager sets PIN back to 654321
        var adminReset = await adminClient.PostAsJsonAsync($"/api/admin/signatures/users/{mgrUser.Id}/reset-pin", new { temporaryPin = "778899" });
        adminReset.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await mgrClient.PostAsJsonAsync("/api/signatures/me/change-pin", new { currentPin = "778899", newPin = "654321" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        // 5. Manager creates correspondence, uploads PDF, and digitally signs attachment
        var corrResp = await mgrClient.PostAsJsonAsync("/api/correspondences", new CreateCorrespondenceCommand(
            CorrespondenceDirection.Outbound, "خطاب", "داخلي", "قرار اعتماد خطة العمل",
            "تفاصيل القرار", null, null, null, null, PriorityLevel.Important, SecrecyLevel.Restricted,
            deptId, null, null, 3, true));
        corrResp.StatusCode.Should().Be(HttpStatusCode.Created);
        var corr = (await corrResp.Content.ReadFromJsonAsync<CorrespondenceDetailDto>())!;

        UploadAttResp att;
        using (var attForm = new MultipartFormDataContent())
        {
            var fc = new ByteArrayContent(BuildSamplePdfBytes("Land Authority Official Decision"));
            fc.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            attForm.Add(fc, "file", "decision.pdf");
            var u = await mgrClient.PostAsync($"/api/attachments/correspondences/{corr.Id}?pageCount=1", attForm);
            u.StatusCode.Should().Be(HttpStatusCode.Created);
            att = (await u.Content.ReadFromJsonAsync<UploadAttResp>())!;
        }

        var signAttResp = await mgrClient.PostAsJsonAsync($"/api/signatures/sign-attachment/{att.Id}", new
        {
            signingPin = "654321",
            includeOfficialStamp = true
        });
        signAttResp.StatusCode.Should().Be(HttpStatusCode.OK, await signAttResp.Content.ReadAsStringAsync());
        var signedMeta = (await signAttResp.Content.ReadFromJsonAsync<SignDocumentResponseDto>())!;
        signedMeta.SignatureAlgorithm.Should().Be("ECDSA-P256-SHA256");

        // 6. Verify BR-SIGN-LOCK blocks editing correspondence or deleting signed immutable attachment
        var updateAttempt = await mgrClient.PutAsJsonAsync($"/api/correspondences/{corr.Id}", new UpdateCorrespondenceCommand(
            corr.Id, "محاولة تعديل بعد التوقيع", null, null, "قرار",
            PriorityLevel.Urgent, SecrecyLevel.Restricted, null, null, null, true));
        updateAttempt.IsSuccessStatusCode.Should().BeFalse();

        var deleteAttAttempt = await mgrClient.DeleteAsync($"/api/attachments/{att.Id}");
        deleteAttAttempt.IsSuccessStatusCode.Should().BeFalse();

        // 7. Download signed PDF -> Verify valid signature + 1-byte tamper detection
        var signedPdfBytes = await mgrClient.GetByteArrayAsync($"/api/signatures/{signedMeta.SignatureId}/download");
        signedPdfBytes.Length.Should().BeGreaterThan(200);

        var verifyClean = await VerifyPdfAsync(mgrClient, signedPdfBytes);
        verifyClean.IsValid.Should().BeTrue();
        verifyClean.Tampered.Should().BeFalse();
        verifyClean.StatusCode.Should().Be("VALID_SIGNATURE");
        verifyClean.SignerNameAr.Should().Be("أ. خالد محمد اليافعي");

        var tamperedBytes = (byte[])signedPdfBytes.Clone();
        tamperedBytes[^12] ^= 0xFF; // Flip 1 byte outside Metadata Keywords
        var verifyTampered = await VerifyPdfAsync(mgrClient, tamperedBytes);
        verifyTampered.IsValid.Should().BeFalse();
        verifyTampered.Tampered.Should().BeTrue();
        verifyTampered.StatusCode.Should().Be("TAMPERED_CONTENT");
        verifyTampered.MessageAr.Should().Contain("تم تعديل محتوى الملف");

        // 8. Provision Deputy + Active AuthorityDelegation -> Countersign "بالإنابة عن"
        var depUserResp = await adminClient.PostAsJsonAsync("/api/admin/users", new
        {
            employeeNumber = "DEP-P05-02",
            fullNameAr = "أ. سامي علي القائم بالأعمال",
            jobTitleAr = "نائب المدير العام",
            departmentId = deptId,
            username = "deputy_signer",
            initialPassword = "DepP05#Pass2026!",
            roleTemplateId = roleDto.Id,
            rlsScopeLevel = 4,
            maxClearanceLevel = 4,
            isAdminAppAllowed = false,
            excludeFromInboxes = false,
            allowedHijriYears = new[] { (short)1448 },
            isSigningEnabled = true,
            signingAuthorityLevel = (byte)2,
            printedTitleAr = "نائب المدير العام",
            temporarySigningPin = "112233",
            mustChangeSigningPin = true
        });
        depUserResp.StatusCode.Should().Be(HttpStatusCode.Created);
        var depUser = (await depUserResp.Content.ReadFromJsonAsync<CreatedUserResp>())!;

        var delResp = await adminClient.PostAsJsonAsync("/api/admin/governance/delegations", new
        {
            delegatorUserId = mgrUser.Id,
            delegateUserId = depUser.Id,
            departmentId = deptId,
            startDateUtc = DateTimeOffset.UtcNow.AddDays(-1),
            endDateUtc = DateTimeOffset.UtcNow.AddDays(5),
            includesSigningAuthority = true,
            reasonAr = "إجازة رسمية للمدير العام"
        });
        delResp.StatusCode.Should().Be(HttpStatusCode.Created);

        await LoginAndChangeAppPasswordAsync(deputyClient, "deputy_signer", "DepP05#Pass2026!", "DepP05#Strong99!");
        (await deputyClient.PostAsJsonAsync("/api/signatures/me/change-pin", new { currentPin = "112233", newPin = "332211" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        var countersignResp = await deputyClient.PostAsJsonAsync($"/api/signatures/sign-attachment/{att.Id}", new
        {
            signingPin = "332211",
            actingForUserId = mgrUser.Id,
            includeOfficialStamp = true
        });
        countersignResp.StatusCode.Should().Be(HttpStatusCode.OK, await countersignResp.Content.ReadAsStringAsync());
        var countersigned = (await countersignResp.Content.ReadFromJsonAsync<SignDocumentResponseDto>())!;
        var countersignedPdf = await deputyClient.GetByteArrayAsync($"/api/signatures/{countersigned.SignatureId}/download");
        var verifyCountersigned = await VerifyPdfAsync(deputyClient, countersignedPdf);
        verifyCountersigned.IsValid.Should().BeTrue();
        verifyCountersigned.ActingForNameAr.Should().Be("أ. خالد محمد اليافعي");

        // 9. Admin revokes Manager's cert -> new sign rejected, historical doc signed BEFORE revocation stays historically valid
        (await adminClient.PostAsJsonAsync($"/api/admin/signatures/users/{mgrUser.Id}/revoke", new { reasonAr = "نقل إداري" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        var newSignAfterRevoke = await mgrClient.PostAsJsonAsync("/api/signatures/sign-letter", new SignLetterCommand(
            null, null, "جهة", "بعد السحب", "نص", null, null, null, null, "654321"));
        newSignAfterRevoke.IsSuccessStatusCode.Should().BeFalse();

        // Issue a signed letter BEFORE revocation scenario via Deputy, then revoke Deputy and verify historical signature validity:
        var deputyLetterResp = await deputyClient.PostAsJsonAsync("/api/signatures/sign-letter", new SignLetterCommand(
            null, null, "رئيس الجهة", "خطاب أرشيف تاريخي", "محتوى معتمد قبل السحب", null, null, null, null, "332211"));
        deputyLetterResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var deputyLetter = (await deputyLetterResp.Content.ReadFromJsonAsync<SignDocumentResponseDto>())!;
        var deputyPdf = await deputyClient.GetByteArrayAsync($"/api/signatures/{deputyLetter.SignatureId}/download");

        (await adminClient.PostAsJsonAsync($"/api/admin/signatures/users/{depUser.Id}/revoke", new { reasonAr = "انتهاء التكليف" }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        var historicalCheck = await adminClient.PostAsync("/api/signatures/verify-document", CreatePdfForm(deputyPdf));
        historicalCheck.StatusCode.Should().Be(HttpStatusCode.OK);
        var histResult = (await historicalCheck.Content.ReadFromJsonAsync<VerifySignatureResponseDto>())!;
        histResult.IsValid.Should().BeTrue();
        histResult.WasCertificateValidAtSigning.Should().BeTrue();
        histResult.CurrentCertificateStatus.Should().Be(SignatureCertificateStatus.Revoked);
        histResult.StatusCode.Should().Be("VALID_HISTORICAL_CERT_REVOKED_LATER");
    }

    private static async Task<AuthLoginResponse> LoginAsync(HttpClient client, string username, string password, string app)
    {
        var resp = await client.PostAsJsonAsync("/api/auth/login", new AuthLoginRequest(username, password, app, "QA-HOST"));
        resp.StatusCode.Should().Be(HttpStatusCode.OK, await resp.Content.ReadAsStringAsync());
        var auth = (await resp.Content.ReadFromJsonAsync<AuthLoginResponse>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        return auth;
    }

    private static async Task LoginAndChangeAppPasswordAsync(HttpClient client, string username, string initialPw, string newPw)
    {
        await LoginAsync(client, username, initialPw, "DesktopWpf");
        var ch = await client.PostAsJsonAsync("/api/auth/change-password", new ChangePasswordRequest(initialPw, newPw));
        ch.StatusCode.Should().Be(HttpStatusCode.NoContent);
        await LoginAsync(client, username, newPw, "DesktopWpf");
    }

    private static MultipartFormDataContent CreatePdfForm(byte[] pdfBytes)
    {
        var form = new MultipartFormDataContent();
        var content = new ByteArrayContent(pdfBytes);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(content, "file", "verify.pdf");
        return form;
    }

    private static async Task<VerifySignatureResponseDto> VerifyPdfAsync(HttpClient client, byte[] pdfBytes)
    {
        using var form = CreatePdfForm(pdfBytes);
        var resp = await client.PostAsync("/api/signatures/verify-document", form);
        resp.StatusCode.Should().Be(HttpStatusCode.OK, await resp.Content.ReadAsStringAsync());
        return (await resp.Content.ReadFromJsonAsync<VerifySignatureResponseDto>())!;
    }

    private static byte[] BuildStampPngBytes()
    {
        using var bmp = new SKBitmap(120, 120);
        using var canvas = new SKCanvas(bmp);
        canvas.Clear(SKColors.Transparent);
        using var paint = new SKPaint { Color = SKColor.Parse("#114B43"), Style = SKPaintStyle.Stroke, StrokeWidth = 4 };
        canvas.DrawCircle(60, 60, 48, paint);
        using var img = SKImage.FromBitmap(bmp);
        using var data = img.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    private static byte[] BuildSignaturePngWithWhiteBg()
    {
        using var bmp = new SKBitmap(200, 80);
        using var canvas = new SKCanvas(bmp);
        canvas.Clear(SKColors.White);
        using var paint = new SKPaint { Color = SKColors.Black, Style = SKPaintStyle.Stroke, StrokeWidth = 3 };
        canvas.DrawLine(20, 50, 180, 30, paint);
        using var img = SKImage.FromBitmap(bmp);
        using var data = img.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    private static byte[] BuildSamplePdfBytes(string title)
    {
        QuestPdfResourceRegistry.EnsureInitialized();
        var doc = QuestPDF.Fluent.Document.Create(c => c.Page(p =>
        {
            p.Size(PageSizes.A4);
            p.Margin(40);
            p.Content().Text(title).FontFamily("Alexandria").FontSize(16);
        }));
        return doc.GeneratePdf();
    }
}
