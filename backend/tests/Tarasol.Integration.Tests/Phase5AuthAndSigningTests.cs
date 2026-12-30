using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Application.Features.Correspondences;
using Tarasol.Domain.Enums;
using Tarasol.Domain.Exceptions;
using Tarasol.Infrastructure.Persistence;
using Tarasol.Infrastructure.Security;
using Xunit;

namespace Tarasol.Integration.Tests;

[Collection("Phase5ApiCollection")]
public sealed class Phase5AuthAndSigningTests
{
    private readonly Phase5ApiWebAppFactory _factory;

    public Phase5AuthAndSigningTests(Phase5ApiWebAppFactory factory)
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
            deviceName = "Phase5Test"
        });
        resp.StatusCode.Should().Be(HttpStatusCode.OK, await resp.Content.ReadAsStringAsync());
        var body = (await resp.Content.ReadFromJsonAsync<AuthLoginResponse>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body.AccessToken);
        return (client, body);
    }

    [Fact]
    public void Argon2PasswordHasher_Respects_Stored_Hash_Parameters()
    {
        var hasher = new Argon2PasswordHasher();
        var (hash, salt) = hasher.HashPassword("Strong@Pass2026!");
        hasher.VerifyPassword("Strong@Pass2026!", hash, salt).Should().BeTrue();
        hasher.VerifyPassword("Wrong@Pass2026!", hash, salt).Should().BeFalse();

        // Simulate older stored hash parameters (m=16384,t=2,p=1) -> must still verify!
        var legacySalt = System.Security.Cryptography.RandomNumberGenerator.GetBytes(32);
        using var a2 = new Konscious.Security.Cryptography.Argon2id(System.Text.Encoding.UTF8.GetBytes("Legacy@Pass1!"))
        {
            Salt = legacySalt,
            MemorySize = 16384,
            Iterations = 2,
            DegreeOfParallelism = 1
        };
        var legacyHash = $"argon2id$m=16384,t=2,p=1${Convert.ToBase64String(a2.GetBytes(32))}";
        hasher.VerifyPassword("Legacy@Pass1!", legacyHash, legacySalt).Should().BeTrue();
    }

    [Fact]
    public async Task Phase5_Refresh_Preserves_Message_PinAutoUnlocks_TamperedQrRejected_And_SignedUploadBlocked()
    {
        // M1-B03: Invalid refresh token returns real message (not generic "بيانات الدخول غير صحيحة")
        var anon = _factory.CreateClient();
        var badRefresh = await anon.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = "invalid-token-xyz" });
        badRefresh.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        var refreshBody = await badRefresh.Content.ReadAsStringAsync();
        refreshBody.Should().Contain("انتهت صلاحية الجلسة");

        // Setup signing profile on chairman, verify M5-B01 auto-unlock after expired PinLockoutEndUtc
        var (chairClient, chairSess) = await LoginAsync("chairman");
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TarasolDbContext>();
            var pki = scope.ServiceProvider.GetRequiredService<ISignaturePkiService>();

            var profile = await db.UserSignatureProfiles.FirstOrDefaultAsync(p => p.UserId == chairSess.User.UserId);
            if (profile is null)
            {
                await pki.ProvisionOrUpdateUserProfileAsync(new ProvisionSignatureProfileCommand(
                    chairSess.User.UserId, true, 3, "رئيس الجهة", null, "123456", false));
                profile = await db.UserSignatureProfiles.FirstAsync(p => p.UserId == chairSess.User.UserId);
            }

            // Lock profile with PinLockoutEndUtc in the past (expired lockout window)
            var past = DateTime.UtcNow.AddMinutes(-20);
            for (var i = 0; i < 5; i++) profile.RecordFailedPin(past, maxAttempts: 5, lockoutMinutes: 15);
            await db.SaveChangesAsync();

            // Verify expired lockout auto-unlocks on valid verify/change attempt (wrong pin increments fresh instead of BR-PIN-LOCKED)
            var act = () => pki.ChangeMySigningPinAsync(chairSess.User.UserId, "000000", "654321");
            await act.Should().ThrowAsync<DomainRuleException>()
                .Where(e => e.RuleCode == "BR-PIN-INVALID");

            // M5-S05: Sign a letter, then forge QR payload with matching sid but tampered signer -> TAMPERED_QR_OR_SEAL!
            var corrResp = await chairClient.PostAsJsonAsync("/api/correspondences", new CreateCorrespondenceCommand(
                CorrespondenceDirection.Internal, "مذكرة", "داخلي", "اختبار المرحلة الخامسة — التوقيع",
                null, null, null, null, null, PriorityLevel.Normal, SecrecyLevel.Public,
                chairSess.User.DepartmentId, null, null, 3, false));
            corrResp.StatusCode.Should().Be(HttpStatusCode.Created);
            var corr = (await corrResp.Content.ReadFromJsonAsync<CorrespondenceDetailDto>())!;

            // Reset PIN back to 123456 (not mustChange)
            await pki.ProvisionOrUpdateUserProfileAsync(new ProvisionSignatureProfileCommand(
                chairSess.User.UserId, true, 3, "رئيس الجهة", null, "123456", false));
            var signHttpResp = await chairClient.PostAsJsonAsync("/api/signatures/sign-letter", new
            {
                correspondenceId = corr.Id,
                letterTemplateId = (Guid?)null,
                recipientTitleAr = "إلى المدير",
                letterSubjectAr = "موضوع",
                letterBody = "نص خطاب للاختبار",
                signatureFooterAr = (string?)null,
                customRightHeader = (string?)null,
                customLeftHeader = (string?)null,
                customFooterText = (string?)null,
                signingPin = "123456",
                actingForUserId = (Guid?)null,
                includeOfficialStamp = false
            });
            signHttpResp.StatusCode.Should().Be(HttpStatusCode.OK, await signHttpResp.Content.ReadAsStringAsync());
            var signRes = (await signHttpResp.Content.ReadFromJsonAsync<SignDocumentResponseDto>())!;

            var forgedQr = JsonSerializer.Serialize(new
            {
                v = 2,
                sid = signRes.SignatureId.ToString("N"),
                cert = signRes.CertificateSerial,
                signer = "شخص مزوّر غير الموقّع"
            });
            var verifyForged = await pki.VerifyDocumentOrQrAsync(null, forgedQr);
            verifyForged.IsValid.Should().BeFalse();
            verifyForged.StatusCode.Should().Be("TAMPERED_QR_OR_SEAL");

            // M5-B06: Uploading new attachment onto a validly signed correspondence must be blocked (BR-SIGN-LOCK)
            using var form = new MultipartFormDataContent();
            var fc = new ByteArrayContent("%PDF-1.4\n%%EOF"u8.ToArray());
            fc.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            form.Add(fc, "file", "new_after_sign.pdf");
            var uploadBlocked = await chairClient.PostAsync($"/api/attachments/correspondences/{corr.Id}", form);
            uploadBlocked.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
            (await uploadBlocked.Content.ReadAsStringAsync()).Should().Contain("BR-SIGN-LOCK");
        }
    }
}
