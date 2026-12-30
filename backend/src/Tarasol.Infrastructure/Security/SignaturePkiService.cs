using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using SkiaSharp;
using Tarasol.Application.Common.Exceptions;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Domain.Constants;
using Tarasol.Domain.Entities.Audit;
using Tarasol.Domain.Entities.Config;
using Tarasol.Domain.Entities.Core;
using Tarasol.Domain.Entities.Dms;
using Tarasol.Domain.Entities.Iam;
using Tarasol.Domain.Entities.Ops;
using Tarasol.Domain.Entities.Reports;
using Tarasol.Domain.Enums;
using Tarasol.Domain.Exceptions;
using Tarasol.Infrastructure.Persistence;
using Tarasol.Infrastructure.Reporting;

namespace Tarasol.Infrastructure.Security;

public sealed partial class SignaturePkiService : ISignaturePkiService
{
    private const int KeySaltSize = 16;
    private const int AesNonceSize = 12;
    private const int AesTagSize = 16;
    private const byte BlobVersion = 1;

    private readonly TarasolDbContext _db;
    private readonly IFileVaultService _vault;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IAuthorityBrandingService _branding;
    private readonly IBarcodeGenerator _barcode;
    private readonly IServerClock _clock;
    private readonly IHijriClockService _hijriClock;
    private readonly ICurrentUserService _currentUser;
    private readonly INotificationBroadcaster _broadcaster;
    private readonly ICorrespondenceVisibilityFilter _visibility;
    private readonly byte[] _masterKey;

    public SignaturePkiService(
        TarasolDbContext db,
        IFileVaultService vault,
        IPasswordHasher passwordHasher,
        IAuthorityBrandingService branding,
        IBarcodeGenerator barcode,
        IServerClock clock,
        IHijriClockService hijriClock,
        ICurrentUserService currentUser,
        INotificationBroadcaster broadcaster,
        IConfiguration configuration,
        IHostEnvironment environment,
        ICorrespondenceVisibilityFilter visibility)
    {
        _db = db;
        _vault = vault;
        _passwordHasher = passwordHasher;
        _branding = branding;
        _barcode = barcode;
        _clock = clock;
        _hijriClock = hijriClock;
        _currentUser = currentUser;
        _broadcaster = broadcaster;
        _visibility = visibility;

        var base64Key = configuration["Vault:MasterKeyBase64"];
        if (!string.IsNullOrWhiteSpace(base64Key))
        {
            _masterKey = Convert.FromBase64String(base64Key);
            if (_masterKey.Length != 32)
            {
                throw new InvalidOperationException("Vault:MasterKeyBase64 must decode to 32 bytes.");
            }
        }
        else if (HostEnvironmentEnvExtensions.IsDevelopment(environment)
                 || HostEnvironmentEnvExtensions.IsEnvironment(environment, "IntegrationTesting"))
        {
            var passphrase = configuration["Vault:DevPassphrase"] ?? "Tarasol_Local_Vault_Dev_Key_Material_2026";
            _masterKey = SHA256.HashData(Encoding.UTF8.GetBytes(passphrase));
        }
        else
        {
            throw new InvalidOperationException("Vault:MasterKeyBase64 must be configured in non-development environments.");
        }
    }

    [GeneratedRegex(@"TarasolSigId=([0-9a-fA-F]{32})", RegexOptions.Compiled)]
    private static partial Regex PdfSigIdRegex();

    public async Task<MySignatureProfileDto> GetMyProfileAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var utcNow = _clock.UtcNow.UtcDateTime;
        var profile = await _db.UserSignatureProfiles
            .AsNoTracking()
            .Include(p => p.OfficialStamp)
            .FirstOrDefaultAsync(p => p.UserId == userId, cancellationToken);

        var rawDelegations = await _db.AuthorityDelegations
            .AsNoTracking()
            .Where(d => d.DelegateUserId == userId
                        && d.IncludesSigningAuthority
                        && !d.IsCancelled
                        && d.StartDateUtc <= utcNow
                        && d.EndDateUtc >= utcNow)
            .ToListAsync(cancellationToken);

        var delegators = new List<AvailableDelegationDto>(rawDelegations.Count);
        if (rawDelegations.Count > 0)
        {
            var delegatorIds = rawDelegations.Select(d => d.DelegatorUserId).Distinct().ToList();
            var usersMap = await _db.Users.AsNoTracking()
                .Where(u => delegatorIds.Contains(u.Id))
                .Select(u => new { u.Id, u.Employee.FullNameAr, u.Employee.JobTitleAr })
                .ToDictionaryAsync(u => u.Id, cancellationToken);

            foreach (var d in rawDelegations)
            {
                if (usersMap.TryGetValue(d.DelegatorUserId, out var uInfo))
                {
                    delegators.Add(new AvailableDelegationDto(
                        d.Id,
                        d.DelegatorUserId,
                        uInfo.FullNameAr,
                        uInfo.JobTitleAr,
                        new DateTimeOffset(d.StartDateUtc, TimeSpan.Zero),
                        new DateTimeOffset(d.EndDateUtc, TimeSpan.Zero)));
                }
            }
        }

        if (profile is null)
        {
            return new MySignatureProfileDto(
                false, 0, string.Empty, null, null, false, null,
                SignatureCertificateStatus.PendingSetup, false, 0, null, null, null, null, null, delegators);
        }

        return new MySignatureProfileDto(
            profile.IsSigningEnabled,
            profile.SigningAuthorityLevel,
            profile.PrintedTitleAr,
            profile.OfficialStampId,
            profile.OfficialStamp?.NameAr,
            !string.IsNullOrWhiteSpace(profile.VisualSignaturePath),
            profile.CertificateSerial,
            profile.CertificateStatus,
            profile.MustChangeSigningPin,
            profile.FailedPinAttempts,
            profile.PinLockoutEndUtc.HasValue ? new DateTimeOffset(profile.PinLockoutEndUtc.Value, TimeSpan.Zero) : null,
            profile.IssuedAtUtc.HasValue ? new DateTimeOffset(profile.IssuedAtUtc.Value, TimeSpan.Zero) : null,
            profile.ExpiresAtUtc.HasValue ? new DateTimeOffset(profile.ExpiresAtUtc.Value, TimeSpan.Zero) : null,
            profile.RevokedAtUtc.HasValue ? new DateTimeOffset(profile.RevokedAtUtc.Value, TimeSpan.Zero) : null,
            profile.RevocationReasonAr,
            delegators);
    }

    public async Task ProvisionOrUpdateUserProfileAsync(ProvisionSignatureProfileCommand command, CancellationToken cancellationToken = default)
    {
        var user = await _db.Users
            .Include(u => u.Employee)
            .FirstOrDefaultAsync(u => u.Id == command.UserId, cancellationToken)
            ?? throw new NotFoundException(nameof(User), command.UserId);

        var (activeYear, _, nowOffset, _) = await _hijriClock.GetCalendarContextAsync(cancellationToken);
        var utcNow = nowOffset.UtcDateTime;
        var actorId = _currentUser.UserId ?? Guid.Empty;
        var title = string.IsNullOrWhiteSpace(command.PrintedTitleAr) ? user.Employee.JobTitleAr : command.PrintedTitleAr.Trim();

        var existing = await _db.UserSignatureProfiles.FirstOrDefaultAsync(p => p.UserId == command.UserId, cancellationToken);
        if (existing is null)
        {
            if (!command.IsSigningEnabled)
            {
                await SyncSignPermissionOverrideAsync(user.Id, false, utcNow, actorId, cancellationToken);
                await _db.SaveChangesAsync(cancellationToken);
                return;
            }

            var pinToUse = ValidateAndNormalizePin(command.TemporarySigningPin);
            var serial = GenerateCertificateSerial(activeYear);
            var (pubPem, pkcs8) = GenerateEcdsaP256KeyPair();
            var encryptedBlob = WrapPrivateKeyWithPin(pkcs8, pinToUse, serial);
            var (pinHash, pinSalt) = _passwordHasher.HashPassword(pinToUse);

            existing = new UserSignatureProfile(
                user.Id,
                true,
                command.SigningAuthorityLevel,
                title,
                command.OfficialStampId,
                serial,
                SignatureCertificateStatus.Active,
                pubPem,
                encryptedBlob,
                pinHash,
                pinSalt,
                command.MustChangeSigningPin,
                utcNow,
                utcNow.AddYears(2),
                actorId);

            if (command.VisualSignatureImageBytes is { Length: > 0 })
            {
                var cleanPng = ConvertSignatureToTransparentPng(command.VisualSignatureImageBytes);
                var stored = await _vault.SaveAuxiliaryEncryptedAsync(cleanPng, "_signatures", user.Id.ToString("N"), cancellationToken);
                existing.SetVisualSignature(stored.StoragePath, stored.Sha256Hash, utcNow, actorId);
            }

            _db.UserSignatureProfiles.Add(existing);
        }
        else
        {
            existing.UpdateConfiguration(
                command.IsSigningEnabled,
                command.SigningAuthorityLevel,
                title,
                command.OfficialStampId,
                utcNow,
                actorId);

            if (!string.IsNullOrWhiteSpace(command.TemporarySigningPin))
            {
                var newPin = ValidateAndNormalizePin(command.TemporarySigningPin);
                var newSerial = GenerateCertificateSerial(activeYear);
                var (pubPem, pkcs8) = GenerateEcdsaP256KeyPair();
                var encryptedBlob = WrapPrivateKeyWithPin(pkcs8, newPin, newSerial);
                var (pinHash, pinSalt) = _passwordHasher.HashPassword(newPin);
                existing.RenewCertificate(newSerial, pubPem, encryptedBlob, pinHash, pinSalt, command.MustChangeSigningPin, utcNow, utcNow.AddYears(2), actorId);
            }

            if (command.VisualSignatureImageBytes is { Length: > 0 })
            {
                var cleanPng = ConvertSignatureToTransparentPng(command.VisualSignatureImageBytes);
                var stored = await _vault.SaveAuxiliaryEncryptedAsync(cleanPng, "_signatures", user.Id.ToString("N"), cancellationToken);
                existing.SetVisualSignature(stored.StoragePath, stored.Sha256Hash, utcNow, actorId);
            }
        }

        await SyncSignPermissionOverrideAsync(user.Id, command.IsSigningEnabled, utcNow, actorId, cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);

        await _broadcaster.BroadcastToUserAsync(user.Id, "SignatureStatusChanged", new
        {
            userId = user.Id,
            certificateStatus = existing.CertificateStatus.ToString(),
            isSigningEnabled = existing.IsSigningEnabled,
            serverTimestampUtc = nowOffset
        }, cancellationToken);
    }

    public async Task UploadMyVisualSignatureAsync(Guid userId, byte[] imageBytes, string fileName, CancellationToken cancellationToken = default)
    {
        var profile = await _db.UserSignatureProfiles.FirstOrDefaultAsync(p => p.UserId == userId, cancellationToken)
            ?? throw new DomainRuleException("BR-SIGN-NOT-ENABLED", "التوقيع الإلكتروني غير مفعّل لحسابك؛ يرجى مراجعة إدارة تقنية المعلومات.");

        var cleanPng = ConvertSignatureToTransparentPng(imageBytes);
        var stored = await _vault.SaveAuxiliaryEncryptedAsync(cleanPng, "_signatures", userId.ToString("N"), cancellationToken);
        profile.SetVisualSignature(stored.StoragePath, stored.Sha256Hash, _clock.UtcNow.UtcDateTime, userId);
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task<byte[]?> GetUserVisualSignaturePngAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var profile = await _db.UserSignatureProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.UserId == userId, cancellationToken);
        if (profile is null || string.IsNullOrWhiteSpace(profile.VisualSignaturePath) || string.IsNullOrWhiteSpace(profile.VisualSignatureSha256))
        {
            return null;
        }
        return await _vault.ReadAuxiliaryDecryptedAsync(profile.VisualSignaturePath, profile.VisualSignatureSha256, cancellationToken);
    }

    public async Task ChangeMySigningPinAsync(Guid userId, string currentPin, string newPin, CancellationToken cancellationToken = default)
    {
        var profile = await _db.UserSignatureProfiles.FirstOrDefaultAsync(p => p.UserId == userId, cancellationToken)
            ?? throw new DomainRuleException("BR-SIGN-NOT-ENABLED", "التوقيع الإلكتروني غير مفعّل لحسابك.");

        var utcNow = _clock.UtcNow.UtcDateTime;
        // M5-B01: auto-unlock PIN lockout once lockout window has expired
        if (profile.CertificateStatus == SignatureCertificateStatus.Locked &&
            profile.PinLockoutEndUtc.HasValue && profile.PinLockoutEndUtc.Value <= utcNow)
        {
            profile.ResetFailedPin();
        }
        if (profile.IsPinLockedOut(utcNow) || profile.CertificateStatus == SignatureCertificateStatus.Locked)
        {
            throw new DomainRuleException("BR-PIN-LOCKED", "رمز التوقيع مقفل بسبب تكرار المحاولات الخاطئة. راجع مسؤول النظام لإعادة التعيين.");
        }

        if (profile.CertificateStatus == SignatureCertificateStatus.Revoked)
        {
            throw new DomainRuleException("BR-SIGN-REVOKED", "شهادة التوقيع الإلكتروني مسحوبة.");
        }

        var trimmedCurrent = (currentPin ?? string.Empty).Trim();
        if (!_passwordHasher.VerifyPassword(trimmedCurrent, profile.SigningPinHash, profile.SigningPinSalt))
        {
            profile.RecordFailedPin(utcNow);
            await RecordPinFailureAuditAsync(userId, profile.FailedPinAttempts >= 5, utcNow, cancellationToken);
            await _db.SaveChangesAsync(cancellationToken);
            throw new DomainRuleException("BR-PIN-INVALID", "رمز التوقيع الحالي (Signing PIN) غير صحيح.");
        }

        var validatedNew = ValidateAndNormalizePin(newPin);
        if (string.Equals(trimmedCurrent, validatedNew, StringComparison.Ordinal))
        {
            throw new DomainRuleException("BR-PIN-REUSE", "يجب أن يختلف رمز التوقيع الجديد عن الرمز المؤقت الحالي.");
        }

        var pkcs8Bytes = UnwrapPrivateKeyWithPin(profile.EncryptedPrivateKeyBlob, trimmedCurrent, profile.CertificateSerial);
        var rewrapped = WrapPrivateKeyWithPin(pkcs8Bytes, validatedNew, profile.CertificateSerial);
        var (newHash, newSalt) = _passwordHasher.HashPassword(validatedNew);

        profile.UpdatePinAndPrivateKey(rewrapped, newHash, newSalt, mustChangeSigningPin: false, utcNow, userId);
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task AdminResetSigningPinAsync(Guid userId, string temporaryPin, CancellationToken cancellationToken = default)
    {
        var profile = await _db.UserSignatureProfiles.FirstOrDefaultAsync(p => p.UserId == userId, cancellationToken)
            ?? throw new NotFoundException(nameof(UserSignatureProfile), userId);

        var (activeYear, _, nowOffset, _) = await _hijriClock.GetCalendarContextAsync(cancellationToken);
        var utcNow = nowOffset.UtcDateTime;
        var actorId = _currentUser.UserId ?? Guid.Empty;
        var normalizedPin = ValidateAndNormalizePin(temporaryPin);

        // Renew asymmetric key pair cleanly wrapped under new temporary PIN while preserving visual signature & stamp
        var serial = GenerateCertificateSerial(activeYear);
        var (pubPem, pkcs8) = GenerateEcdsaP256KeyPair();
        var encryptedBlob = WrapPrivateKeyWithPin(pkcs8, normalizedPin, serial);
        var (pinHash, pinSalt) = _passwordHasher.HashPassword(normalizedPin);

        var userActive = await _db.Users.AsNoTracking().AnyAsync(u => u.Id == userId && u.IsActive && !u.IsDeleted, cancellationToken);
        profile.RenewCertificate(serial, pubPem, encryptedBlob, pinHash, pinSalt, mustChangeSigningPin: true, utcNow, utcNow.AddYears(2), actorId);
        if (userActive)
        {
            await SyncSignPermissionOverrideAsync(userId, true, utcNow, actorId, cancellationToken);
        }
        await _db.SaveChangesAsync(cancellationToken);

        await _broadcaster.BroadcastToUserAsync(userId, "SignatureStatusChanged", new
        {
            userId,
            certificateStatus = profile.CertificateStatus.ToString(),
            mustChangeSigningPin = true,
            serverTimestampUtc = nowOffset
        }, cancellationToken);
    }

    public async Task RevokeUserCertificateAsync(Guid userId, string reasonAr, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(reasonAr))
        {
            throw new DomainRuleException("BR-SIGN-REVOKE-REASON", "يلزم ذكر سبب سحب أو إيقاف شهادة التوقيع الإلكتروني.");
        }

        var profile = await _db.UserSignatureProfiles.FirstOrDefaultAsync(p => p.UserId == userId, cancellationToken)
            ?? throw new NotFoundException(nameof(UserSignatureProfile), userId);

        var nowOffset = _clock.UtcNow;
        var actorId = _currentUser.UserId ?? Guid.Empty;
        profile.RevokeCertificate(reasonAr, nowOffset.UtcDateTime, actorId);
        await SyncSignPermissionOverrideAsync(userId, false, nowOffset.UtcDateTime, actorId, cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);

        await _broadcaster.BroadcastToUserAsync(userId, "SignatureStatusChanged", new
        {
            userId,
            certificateStatus = profile.CertificateStatus.ToString(),
            reasonAr,
            serverTimestampUtc = nowOffset
        }, cancellationToken);
    }

    public async Task RenewUserCertificateAsync(Guid userId, string? temporaryPin, CancellationToken cancellationToken = default)
    {
        var profile = await _db.UserSignatureProfiles.FirstOrDefaultAsync(p => p.UserId == userId, cancellationToken)
            ?? throw new NotFoundException(nameof(UserSignatureProfile), userId);

        var pin = ValidateAndNormalizePin(temporaryPin);
        var (activeYear, _, nowOffset, _) = await _hijriClock.GetCalendarContextAsync(cancellationToken);
        var utcNow = nowOffset.UtcDateTime;
        var actorId = _currentUser.UserId ?? Guid.Empty;

        var serial = GenerateCertificateSerial(activeYear);
        var (pubPem, pkcs8) = GenerateEcdsaP256KeyPair();
        var encryptedBlob = WrapPrivateKeyWithPin(pkcs8, pin, serial);
        var (pinHash, pinSalt) = _passwordHasher.HashPassword(pin);

        var userActive = await _db.Users.AsNoTracking().AnyAsync(u => u.Id == userId && u.IsActive && !u.IsDeleted, cancellationToken);
        profile.RenewCertificate(serial, pubPem, encryptedBlob, pinHash, pinSalt, mustChangeSigningPin: true, utcNow, utcNow.AddYears(2), actorId);
        if (userActive)
        {
            await SyncSignPermissionOverrideAsync(userId, true, utcNow, actorId, cancellationToken);
        }
        await _db.SaveChangesAsync(cancellationToken);

        await _broadcaster.BroadcastToUserAsync(userId, "SignatureStatusChanged", new
        {
            userId,
            certificateStatus = profile.CertificateStatus.ToString(),
            mustChangeSigningPin = true,
            serverTimestampUtc = nowOffset
        }, cancellationToken);
    }

    public async Task<OfficialStampDto> CreateOfficialStampAsync(string code, string nameAr, Guid? departmentId, byte[] imageBytes, CancellationToken cancellationToken = default)
    {
        var cleanCode = code.Trim().ToUpperInvariant();
        if (await _db.OfficialStamps.AnyAsync(s => s.Code == cleanCode, cancellationToken))
        {
            throw new DomainRuleException("BR-STAMP-DUP", $"يوجد ختم رسمي مسبق بنفس الرمز ({cleanCode}).");
        }

        var pngBytes = NormalizeStampPng(imageBytes);
        var stored = await _vault.SaveAuxiliaryEncryptedAsync(pngBytes, "_stamps", cleanCode, cancellationToken);
        var stamp = new OfficialStamp(cleanCode, nameAr, departmentId, stored.StoragePath, stored.Sha256Hash, _clock.UtcNow.UtcDateTime, _currentUser.UserId);
        _db.OfficialStamps.Add(stamp);
        await _db.SaveChangesAsync(cancellationToken);

        string? deptName = null;
        if (departmentId.HasValue)
        {
            deptName = await _db.Departments.AsNoTracking().Where(d => d.Id == departmentId.Value).Select(d => d.NameAr).FirstOrDefaultAsync(cancellationToken);
        }

        return new OfficialStampDto(stamp.Id, stamp.Code, stamp.NameAr, stamp.DepartmentId, deptName, stamp.IsActive, $"/api/signatures/stamps/{stamp.Id}/image");
    }

    public async Task<byte[]?> GetOfficialStampPngAsync(Guid stampId, CancellationToken cancellationToken = default)
    {
        var stamp = await _db.OfficialStamps.AsNoTracking().FirstOrDefaultAsync(s => s.Id == stampId && s.IsActive, cancellationToken);
        if (stamp is null) return null;
        return await _vault.ReadAuxiliaryDecryptedAsync(stamp.ImageStoragePath, stamp.Sha256Hash, cancellationToken);
    }

    public async Task<byte[]?> GetSignedDocumentPdfAsync(Guid signatureId, CancellationToken cancellationToken = default)
    {
        var sig = await _db.DigitalSignatures
            .AsNoTracking()
            .Include(s => s.Attachment)
            .FirstOrDefaultAsync(s => s.Id == signatureId, cancellationToken);
        if (sig is null) return null;

        var actorId = _currentUser.UserId ?? Guid.Empty;
        var utcNow = _clock.UtcNow.UtcDateTime;
        byte[]? resultBytes = null;
        if (sig.Attachment is not null)
        {
            await using var stream = await _vault.OpenDecryptedStreamAsync(
                sig.Attachment.StoredRelativePath, sig.Attachment.Sha256Hash, sig.Attachment.Id, actorId, cancellationToken);
            using var ms = new MemoryStream();
            await stream.CopyToAsync(ms, cancellationToken);
            resultBytes = ms.ToArray();
        }
        else if (!string.IsNullOrWhiteSpace(sig.SignedStoragePath))
        {
            resultBytes = await _vault.ReadAuxiliaryDecryptedAsync(sig.SignedStoragePath, sig.DocumentSha256, cancellationToken);
        }

        if (resultBytes is not null)
        {
            _db.AuditLogs.Add(new AuditLog(
                utcNow, actorId == Guid.Empty ? null : actorId, _currentUser.Username, null, _currentUser.IpAddress,
                "SignedDocumentDownloaded", nameof(DigitalSignature), sig.Id.ToString(),
                null, JsonSerializer.Serialize(new { sig.CorrespondenceId, sig.DocumentSha256 }), null,
                $"تنزيل وثيقة موقعة إلكترونياً ({sig.CertificateSerialSnapshot})"));
            await _db.SaveChangesAsync(cancellationToken);
        }

        return resultBytes;
    }

    public async Task<SignDocumentResponseDto> SignLetterAsync(Guid signerUserId, SignLetterCommand command, CancellationToken cancellationToken = default)
    {
        var signer = await _db.Users
            .Include(u => u.Employee).ThenInclude(e => e.Department)
            .FirstOrDefaultAsync(u => u.Id == signerUserId && u.IsActive, cancellationToken)
            ?? throw new NotFoundException(nameof(User), signerUserId);

        var (activeYear, hijriNow, nowOffset, _) = await _hijriClock.GetCalendarContextAsync(cancellationToken);
        var utcNow = nowOffset.UtcDateTime;

        var profile = await _db.UserSignatureProfiles
            .Include(p => p.OfficialStamp)
            .FirstOrDefaultAsync(p => p.UserId == signerUserId, cancellationToken)
            ?? throw new DomainRuleException("BR-SIGN-NOT-ENABLED", "لا يملك هذا المستخدم ملف توقيع إلكتروني معتمد.");

        Correspondence? corr = null;
        if (command.CorrespondenceId.HasValue)
        {
            if (!await _visibility.CanAccessCorrespondenceAsync(command.CorrespondenceId.Value, cancellationToken))
            {
                throw new NotFoundException(nameof(Correspondence), command.CorrespondenceId.Value);
            }

            corr = await _db.Correspondences
                .Include(c => c.OwnerDepartment)
                .FirstOrDefaultAsync(c => c.Id == command.CorrespondenceId.Value, cancellationToken)
                ?? throw new NotFoundException(nameof(Correspondence), command.CorrespondenceId.Value);

            if (corr.Status is CorrespondenceStatus.Archived or CorrespondenceStatus.Closed)
            {
                throw new DomainRuleException("BR-ARCHIVED-LOCK", "لا يمكن توقيع معاملة مؤرشفة أو مغلقة.");
            }
        }

        using var ecdsa = await VerifyPinAndUnlockKeyAsync(profile, command.SigningPin, utcNow, cancellationToken);
        var (actingForName, delegationId) = await ResolveDelegationAsync(
            signerUserId,
            command.ActingForUserId,
            corr?.CurrentHolderDepartmentId ?? corr?.OwnerDepartmentId ?? signer.Employee.DepartmentId,
            utcNow,
            cancellationToken);

        var branding = await _branding.GetBrandingAsync(cancellationToken);
        var logo = await _branding.GetLogoAsync(cancellationToken);

        Domain.Entities.Config.LetterTemplate? tpl = null;
        if (command.LetterTemplateId.HasValue)
        {
            tpl = await _db.LetterTemplates.AsNoTracking()
                .FirstOrDefaultAsync(t => t.Id == command.LetterTemplateId.Value && t.IsActive, cancellationToken);
        }

        var attCount = corr is not null
            ? await _db.Attachments.AsNoTracking().CountAsync(a => a.CorrespondenceId == corr.Id && !a.IsDeleted, cancellationToken)
            : 0;

        var visualSigPng = !string.IsNullOrWhiteSpace(profile.VisualSignaturePath) && !string.IsNullOrWhiteSpace(profile.VisualSignatureSha256)
            ? await _vault.ReadAuxiliaryDecryptedAsync(profile.VisualSignaturePath, profile.VisualSignatureSha256, cancellationToken)
            : null;
        var stampPng = command.IncludeOfficialStamp && profile.SigningAuthorityLevel >= 2 && profile.OfficialStamp is { IsActive: true }
            ? await _vault.ReadAuxiliaryDecryptedAsync(profile.OfficialStamp.ImageStoragePath, profile.OfficialStamp.Sha256Hash, cancellationToken)
            : null;

        var sigId = Guid.NewGuid();
        var attId = Guid.NewGuid();
        var regNum = corr?.RegistryNumber ?? $"SIGNED-{hijriNow.Replace("-", "")}-{sigId.ToString("N")[..4].ToUpperInvariant()}";
        var recipientText = string.IsNullOrWhiteSpace(command.RecipientTitleAr) ? "السادة / المعنيين المحترمين" : command.RecipientTitleAr.Trim();
        var subjectText = string.IsNullOrWhiteSpace(command.LetterSubjectAr)
            ? (corr?.Subject ?? tpl?.NameAr ?? "خطاب رسمي موقّع إلكترونياً")
            : command.LetterSubjectAr.Trim();
        var deptName = corr?.OwnerDepartment?.NameAr ?? signer.Employee.Department.NameAr;
        var gregorianText = utcNow.ToString("yyyy-MM-dd");

        var resolvedBody = string.IsNullOrWhiteSpace(command.LetterBody)
            ? (tpl?.BodyTemplate ?? string.Empty)
            : command.LetterBody;
        resolvedBody = resolvedBody
            .Replace("{{RegistryNumber}}", regNum, StringComparison.OrdinalIgnoreCase)
            .Replace("{{RecipientTitle}}", recipientText, StringComparison.OrdinalIgnoreCase)
            .Replace("{{HijriDate}}", hijriNow, StringComparison.OrdinalIgnoreCase)
            .Replace("{{GregorianDate}}", gregorianText, StringComparison.OrdinalIgnoreCase)
            .Replace("{{Subject}}", subjectText, StringComparison.OrdinalIgnoreCase)
            .Replace("{{Department}}", deptName, StringComparison.OrdinalIgnoreCase);

        var templateClosing = !string.IsNullOrWhiteSpace(command.SignatureFooterAr)
            ? command.SignatureFooterAr.Trim()
            : (!string.IsNullOrWhiteSpace(tpl?.DefaultFooterText) ? tpl!.DefaultFooterText!.Trim() : tpl?.FooterText?.Trim());
        var resolvedFooter = !string.IsNullOrWhiteSpace(command.CustomFooterText)
            ? command.CustomFooterText.Trim()
            : (!string.IsNullOrWhiteSpace(tpl?.DefaultFooterText) ? tpl!.DefaultFooterText!.Trim() : tpl?.FooterText?.Trim());

        var qrObj = new
        {
            v = 2,
            sid = sigId.ToString("N"),
            cert = profile.CertificateSerial,
            reg = regNum,
            signer = signer.Employee.FullNameAr,
            ts = nowOffset.ToUnixTimeSeconds(),
            alg = "ECDSA-P256-SHA256"
        };
        var signedQrPayload = JsonSerializer.Serialize(qrObj);
        var qrPng = _barcode.GenerateQrPng(signedQrPayload, 5);
        var c128Png = _barcode.GenerateCode128Png(regNum, 220, 44);

        var signerEntry = new RenderedSignerBlock(
            signer.Employee.FullNameAr,
            profile.PrintedTitleAr,
            actingForName,
            profile.CertificateSerial,
            hijriNow,
            visualSigPng,
            stampPng);

        var pdfBytes = BuildSignedLetterPdf(
            sigId,
            branding,
            logo,
            deptName,
            regNum,
            hijriNow,
            gregorianText,
            attCount,
            recipientText,
            subjectText,
            resolvedBody,
            templateClosing,
            command.CustomRightHeader,
            command.CustomLeftHeader,
            resolvedFooter,
            [signerEntry],
            qrPng,
            c128Png);

        var docSha256 = Convert.ToHexString(SHA256.HashData(pdfBytes));
        var signatureBytes = ecdsa.SignData(pdfBytes, HashAlgorithmName.SHA256);
        var signatureB64 = Convert.ToBase64String(signatureBytes);
        var authoritySealB64 = ComputeAuthorityCaSeal(sigId, docSha256, profile.CertificateSerial, utcNow);

        Guid? savedAttId = null;
        string? signedStoragePath;

        if (corr is not null)
        {
            var nextVer = (await _db.Attachments.AsNoTracking()
                .Where(a => a.CorrespondenceId == corr.Id)
                .Select(a => (int?)a.VersionNumber)
                .MaxAsync(cancellationToken) ?? 0) + 1;

            var parsedHijri = Domain.ValueObjects.OfficialHijriDate.Parse(hijriNow);
            await using var pdfStream = new MemoryStream(pdfBytes, writable: false);
            var stored = await _vault.SaveEncryptedAsync(
                pdfStream,
                $"{regNum.Replace('/', '-')}_signed_v{nextVer}.pdf",
                "application/pdf",
                activeYear,
                parsedHijri.Month,
                attId,
                cancellationToken);

            var pageCount = OperatingSystem.IsWindows() || OperatingSystem.IsLinux() || OperatingSystem.IsMacOS()
                ? Math.Max(1, PDFtoImage.Conversion.GetPageCount(pdfBytes))
                : 1;

            var att = new Attachment(
                attId,
                corr.Id,
                $"{regNum.Replace('/', '-')}_signed_v{nextVer}.pdf",
                stored.StoragePath,
                "application/pdf",
                ".pdf",
                stored.FileSizeBytes,
                stored.Sha256Hash,
                stored.EncryptionKeyVersion,
                pageCount,
                AttachmentScanMode.DigitalUpload,
                true,
                signerUserId,
                utcNow,
                nextVer);
            att.MarkSignedImmutable(utcNow, signerUserId);
            _db.Attachments.Add(att);

            savedAttId = attId;
            signedStoragePath = stored.StoragePath;
            corr.SetSignedQrPayload(signedQrPayload);
            _db.CorrespondenceHistoryEntries.Add(new CorrespondenceHistoryEntry(
                corr.Id,
                utcNow,
                hijriNow,
                signerUserId,
                signer.Employee.FullNameAr,
                "DigitalSign",
                actingForName is null
                    ? $"توقيع إلكتروني مشفّر ({profile.CertificateSerial})"
                    : $"توقيع إلكتروني بالإنابة عن {actingForName} ({profile.CertificateSerial})"));
        }
        else
        {
            var storedAux = await _vault.SaveAuxiliaryEncryptedAsync(pdfBytes, "_signed_letters", sigId.ToString("N"), cancellationToken);
            signedStoragePath = storedAux.StoragePath;
        }

        var digSig = new DigitalSignature(
            sigId,
            corr?.Id,
            savedAttId,
            signerUserId,
            profile.Id,
            profile.CertificateSerial,
            profile.PublicKeyPem,
            signer.Employee.FullNameAr,
            profile.PrintedTitleAr,
            profile.SigningAuthorityLevel,
            actingForName is null ? null : command.ActingForUserId,
            actingForName,
            delegationId,
            docSha256,
            "ECDSA-P256-SHA256",
            signatureB64,
            authoritySealB64,
            signedQrPayload,
            utcNow,
            hijriNow,
            signedStoragePath);

        _db.DigitalSignatures.Add(digSig);
        await _db.SaveChangesAsync(cancellationToken);

        return new SignDocumentResponseDto(
            sigId,
            savedAttId,
            corr?.Id,
            profile.CertificateSerial,
            docSha256,
            "ECDSA-P256-SHA256",
            signedQrPayload,
            nowOffset,
            hijriNow,
            "تم اعتماد الوثيقة وتوقيعها إلكترونياً وحفظها غير قابلة للتعديل في الخزنة.");
    }

    public async Task<SignDocumentResponseDto> SignExistingAttachmentAsync(Guid signerUserId, SignAttachmentCommand command, CancellationToken cancellationToken = default)
    {
        var att = await _db.Attachments
            .Include(a => a.Correspondence).ThenInclude(c => c.OwnerDepartment)
            .FirstOrDefaultAsync(a => a.Id == command.AttachmentId, cancellationToken)
            ?? throw new NotFoundException(nameof(Attachment), command.AttachmentId);

        if (!await _visibility.CanAccessCorrespondenceAsync(att.CorrespondenceId, cancellationToken))
        {
            throw new NotFoundException(nameof(Attachment), command.AttachmentId);
        }

        if (att.Correspondence.Status is CorrespondenceStatus.Archived or CorrespondenceStatus.Closed)
        {
            throw new DomainRuleException("BR-ARCHIVED-LOCK", "لا يمكن توقيع مرفق ضمن معاملة مؤرشفة أو مغلقة.");
        }

        if (!string.Equals(att.FileExtension, ".pdf", StringComparison.OrdinalIgnoreCase)
            && !att.MimeType.Contains("pdf", StringComparison.OrdinalIgnoreCase))
        {
            throw new DomainRuleException("BR-SIGN-PDF-ONLY", "التوقيع التراكمي للمرفقات يدعم ملفات PDF فقط.");
        }

        var signer = await _db.Users
            .Include(u => u.Employee).ThenInclude(e => e.Department)
            .FirstOrDefaultAsync(u => u.Id == signerUserId && u.IsActive, cancellationToken)
            ?? throw new NotFoundException(nameof(User), signerUserId);

        var (activeYear, hijriNow, nowOffset, _) = await _hijriClock.GetCalendarContextAsync(cancellationToken);
        var utcNow = nowOffset.UtcDateTime;

        var profile = await _db.UserSignatureProfiles
            .Include(p => p.OfficialStamp)
            .FirstOrDefaultAsync(p => p.UserId == signerUserId, cancellationToken)
            ?? throw new DomainRuleException("BR-SIGN-NOT-ENABLED", "لا يملك هذا المستخدم ملف توقيع إلكتروني معتمد.");

        using var ecdsa = await VerifyPinAndUnlockKeyAsync(profile, command.SigningPin, utcNow, cancellationToken);
        var (actingForName, delegationId) = await ResolveDelegationAsync(
            signerUserId,
            command.ActingForUserId,
            att.Correspondence.CurrentHolderDepartmentId ?? att.Correspondence.OwnerDepartmentId,
            utcNow,
            cancellationToken);

        await using var origStream = await _vault.OpenDecryptedStreamAsync(att.StoredRelativePath, att.Sha256Hash, att.Id, signerUserId, cancellationToken);
        using var origMs = new MemoryStream();
        await origStream.CopyToAsync(origMs, cancellationToken);
        var origPdfBytes = origMs.ToArray();

        // Gather existing valid signatures on this correspondence + append new countersigner block onto final PDF
        var priorSigs = await _db.DigitalSignatures
            .AsNoTracking()
            .Where(s => s.CorrespondenceId == att.CorrespondenceId && s.Status == DigitalSignatureStatus.Valid)
            .OrderBy(s => s.SignedAtUtc)
            .ToListAsync(cancellationToken);

        var signerBlocks = new List<RenderedSignerBlock>();
        foreach (var prev in priorSigs)
        {
            signerBlocks.Add(new RenderedSignerBlock(
                prev.SignerNameSnapshotAr,
                prev.SignerTitleSnapshotAr,
                prev.ActingForNameSnapshotAr,
                prev.CertificateSerialSnapshot,
                prev.SignedHijriDate,
                await GetUserVisualSignaturePngAsync(prev.SignerUserId, cancellationToken),
                null));
        }

        var visualSigPng = !string.IsNullOrWhiteSpace(profile.VisualSignaturePath) && !string.IsNullOrWhiteSpace(profile.VisualSignatureSha256)
            ? await _vault.ReadAuxiliaryDecryptedAsync(profile.VisualSignaturePath, profile.VisualSignatureSha256, cancellationToken)
            : null;
        var stampPng = command.IncludeOfficialStamp && profile.SigningAuthorityLevel >= 2 && profile.OfficialStamp is { IsActive: true }
            ? await _vault.ReadAuxiliaryDecryptedAsync(profile.OfficialStamp.ImageStoragePath, profile.OfficialStamp.Sha256Hash, cancellationToken)
            : null;

        signerBlocks.Add(new RenderedSignerBlock(
            signer.Employee.FullNameAr,
            profile.PrintedTitleAr,
            actingForName,
            profile.CertificateSerial,
            hijriNow,
            visualSigPng,
            stampPng));

        var sigId = Guid.NewGuid();
        var newAttId = Guid.NewGuid();
        var regNum = att.Correspondence.RegistryNumber;

        var qrObj = new
        {
            v = 2,
            sid = sigId.ToString("N"),
            cert = profile.CertificateSerial,
            reg = regNum,
            signer = signer.Employee.FullNameAr,
            ts = nowOffset.ToUnixTimeSeconds(),
            alg = "ECDSA-P256-SHA256"
        };
        var signedQrPayload = JsonSerializer.Serialize(qrObj);
        var qrPng = _barcode.GenerateQrPng(signedQrPayload, 5);

        var branding = await _branding.GetBrandingAsync(cancellationToken);
        var logo = await _branding.GetLogoAsync(cancellationToken);
        var finalPdf = BuildCountersignedAttachmentPdf(sigId, branding, logo, origPdfBytes, att.OriginalFileName, hijriNow, utcNow.ToString("yyyy-MM-dd"), signerBlocks, qrPng);
        var docSha256 = Convert.ToHexString(SHA256.HashData(finalPdf));
        var signatureB64 = Convert.ToBase64String(ecdsa.SignData(finalPdf, HashAlgorithmName.SHA256));
        var authoritySealB64 = ComputeAuthorityCaSeal(sigId, docSha256, profile.CertificateSerial, utcNow);

        var nextVer = (await _db.Attachments.AsNoTracking()
            .Where(a => a.CorrespondenceId == att.CorrespondenceId)
            .Select(a => (int?)a.VersionNumber)
            .MaxAsync(cancellationToken) ?? 0) + 1;

        var parsedHijri = Domain.ValueObjects.OfficialHijriDate.Parse(hijriNow);
        var signedName = $"{Path.GetFileNameWithoutExtension(att.OriginalFileName)}_countersigned_v{nextVer}.pdf";
        await using var outMs = new MemoryStream(finalPdf, writable: false);
        var stored = await _vault.SaveEncryptedAsync(outMs, signedName, "application/pdf", activeYear, parsedHijri.Month, newAttId, cancellationToken);

        var pageCount = OperatingSystem.IsWindows() || OperatingSystem.IsLinux() || OperatingSystem.IsMacOS()
            ? Math.Max(1, PDFtoImage.Conversion.GetPageCount(finalPdf))
            : 1;

        var newAtt = new Attachment(
            newAttId, att.CorrespondenceId, signedName, stored.StoragePath, "application/pdf", ".pdf",
            stored.FileSizeBytes, stored.Sha256Hash, stored.EncryptionKeyVersion, pageCount,
            AttachmentScanMode.DigitalUpload, true, signerUserId, utcNow, nextVer);
        newAtt.MarkSignedImmutable(utcNow, signerUserId);
        att.MarkSignedImmutable(utcNow, signerUserId);

        att.Correspondence.SetSignedQrPayload(signedQrPayload);
        _db.Attachments.Add(newAtt);
        _db.DigitalSignatures.Add(new DigitalSignature(
            sigId, att.CorrespondenceId, newAttId, signerUserId, profile.Id,
            profile.CertificateSerial, profile.PublicKeyPem, signer.Employee.FullNameAr, profile.PrintedTitleAr,
            profile.SigningAuthorityLevel, actingForName is null ? null : command.ActingForUserId, actingForName,
            delegationId, docSha256, "ECDSA-P256-SHA256", signatureB64, authoritySealB64,
            signedQrPayload, utcNow, hijriNow));

        _db.CorrespondenceHistoryEntries.Add(new CorrespondenceHistoryEntry(
            att.CorrespondenceId, utcNow, hijriNow, signerUserId, signer.Employee.FullNameAr,
            "DigitalSign", $"توقيع واعتماد تراكمي على المرفق ({signedName}) — شهادة {profile.CertificateSerial}"));

        await _db.SaveChangesAsync(cancellationToken);

        return new SignDocumentResponseDto(
            sigId, newAttId, att.CorrespondenceId, profile.CertificateSerial,
            docSha256, "ECDSA-P256-SHA256", signedQrPayload, nowOffset, hijriNow,
            "تمت إضافة التوقيع الإلكتروني وقفل النسخة المختومة بنجاح.");
    }

    public async Task RevokeCorrespondenceSignaturesForReissueAsync(Guid actorUserId, Guid correspondenceId, string reasonAr, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(reasonAr))
        {
            throw new DomainRuleException("BR-REISSUE-REASON", "يلزم توضيح سبب إبطال التوقيع لإصدار نسخة مصححة.");
        }

        var (_, hijriNow, nowOffset, _) = await _hijriClock.GetCalendarContextAsync(cancellationToken);
        var utcNow = nowOffset.UtcDateTime;

        if (!await _visibility.CanAccessCorrespondenceAsync(correspondenceId, cancellationToken))
        {
            throw new NotFoundException(nameof(Correspondence), correspondenceId);
        }

        var actor = await _db.Users.AsNoTracking()
            .Include(u => u.Employee)
            .Include(u => u.RoleTemplate)
            .FirstOrDefaultAsync(u => u.Id == actorUserId && u.IsActive, cancellationToken)
            ?? throw new UnauthorizedAccessException();
        var actorName = actor.Employee.FullNameAr;

        var precheckSigs = await _db.DigitalSignatures.AsNoTracking()
            .Where(s => s.CorrespondenceId == correspondenceId && s.Status == DigitalSignatureStatus.Valid)
            .Select(s => new { s.SignerUserId, s.ActingForUserId })
            .ToListAsync(cancellationToken);
        if (precheckSigs.Count == 0)
        {
            throw new DomainRuleException("BR-NO-ACTIVE-SIG", "لا توجد توقيعات سارية لإبطالها على هذه المعاملة.");
        }

        var isSignerOrDelegator = precheckSigs.Any(s => s.SignerUserId == actorUserId || s.ActingForUserId == actorUserId);
        var isExecutive = string.Equals(actor.RoleTemplate.Code, RoleCodes.ExecutiveLeadership, StringComparison.OrdinalIgnoreCase);
        if (!isSignerOrDelegator && !isExecutive)
        {
            throw new ForbiddenAccessException("BR-REISSUE-OWNER", "يُسمح بإبطال التوقيع لإعادة الإصدار فقط للموقّع الأصلي أو المسؤول الموقَّع بالإنابة عنه أو القيادة العليا.");
        }

        var executionStrategy = _db.Database.CreateExecutionStrategy();
        await executionStrategy.ExecuteAsync(async () =>
        {
            await using var transaction = await _db.Database.BeginTransactionAsync(
                System.Data.IsolationLevel.Serializable,
                cancellationToken);
            var activeSigs = await _db.DigitalSignatures
                .Where(s => s.CorrespondenceId == correspondenceId && s.Status == DigitalSignatureStatus.Valid)
                .ToListAsync(cancellationToken);

            if (activeSigs.Count == 0)
            {
                throw new DomainRuleException("BR-NO-ACTIVE-SIG", "لا توجد توقيعات سارية لإبطالها على هذه المعاملة.");
            }

            await _db.Database.ExecuteSqlInterpolatedAsync(
                $"EXEC [core].[RevokeDigitalSignaturesForReissue] {correspondenceId}, {reasonAr.Trim()}, {actorUserId}, {utcNow}",
                cancellationToken);

            _db.CorrespondenceHistoryEntries.Add(new CorrespondenceHistoryEntry(
                correspondenceId, utcNow, hijriNow, actorUserId, actorName,
                "SignatureRevokedByReissue", $"تم إبطال التوقيع ({activeSigs.Count}) لإصدار نسخة مصححة: {reasonAr.Trim()}"));
            _db.AuditLogs.Add(new AuditLog(
                utcNow, actorUserId, actorName, null, _currentUser.IpAddress,
                "SignatureRevokedByReissue", nameof(DigitalSignature), correspondenceId.ToString(),
                null, JsonSerializer.Serialize(new { revokedCount = activeSigs.Count, reasonAr = reasonAr.Trim() }), null,
                $"إبطال {activeSigs.Count} توقيع إلكتروني لإعادة الإصدار"));

            await _db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        });
    }

    public async Task<VerifySignatureResponseDto> VerifyDocumentOrQrAsync(byte[]? pdfBytes, string? qrPayload, CancellationToken cancellationToken = default)
    {
        DigitalSignature? sig = null;
        string? uploadedSha = null;

        if (pdfBytes is { Length: > 0 })
        {
            uploadedSha = Convert.ToHexString(SHA256.HashData(pdfBytes));
            var asciiScan = Encoding.Latin1.GetString(pdfBytes);
            var m = PdfSigIdRegex().Match(asciiScan);
            if (m.Success && Guid.TryParseExact(m.Groups[1].Value, "N", out var parsedSigId))
            {
                sig = await _db.DigitalSignatures.AsNoTracking().FirstOrDefaultAsync(s => s.Id == parsedSigId, cancellationToken);
            }

            sig ??= await _db.DigitalSignatures.AsNoTracking()
                .FirstOrDefaultAsync(s => s.DocumentSha256 == uploadedSha, cancellationToken);
        }
        else if (!string.IsNullOrWhiteSpace(qrPayload))
        {
            try
            {
                using var doc = JsonDocument.Parse(qrPayload);
                var root = doc.RootElement;
                if (root.TryGetProperty("sid", out var sidProp)
                    && Guid.TryParseExact(sidProp.GetString(), "N", out var sid))
                {
                    var candidate = await _db.DigitalSignatures.AsNoTracking().FirstOrDefaultAsync(s => s.Id == sid, cancellationToken);
                    if (candidate is not null)
                    {
                        var certOk = !root.TryGetProperty("cert", out var certProp) || string.Equals(certProp.GetString(), candidate.CertificateSerialSnapshot, StringComparison.OrdinalIgnoreCase);
                        var signerOk = !root.TryGetProperty("signer", out var signerProp) || string.Equals(signerProp.GetString(), candidate.SignerNameSnapshotAr, StringComparison.Ordinal);
                        var sealOk = string.IsNullOrWhiteSpace(candidate.AuthorityCaSealBase64) ||
                            string.Equals(candidate.AuthorityCaSealBase64, ComputeAuthorityCaSeal(candidate.Id, candidate.DocumentSha256, candidate.CertificateSerialSnapshot, candidate.SignedAtUtc), StringComparison.Ordinal);
                        if (!certOk || !signerOk || !sealOk)
                        {
                            return new VerifySignatureResponseDto(
                                false, true, "TAMPERED_QR_OR_SEAL",
                                "تحذير: بيانات رمز QR أو ختم الجهة الرقمي غير مطابقة للسجل الرسمي!",
                                candidate.Status, null, false,
                                candidate.SignerNameSnapshotAr, candidate.SignerTitleSnapshotAr, candidate.ActingForNameSnapshotAr,
                                candidate.CertificateSerialSnapshot, new DateTimeOffset(candidate.SignedAtUtc, TimeSpan.Zero),
                                candidate.SignedHijriDate, candidate.DocumentSha256);
                        }
                        sig = candidate;
                    }
                }
            }
            catch
            {
                // Ignore JSON error, return not found below
            }
        }

        if (sig is null)
        {
            return new VerifySignatureResponseDto(
                false, false, "SIGNATURE_NOT_FOUND",
                "لم يتم العثور على توقيع إلكتروني مسجل يطابق هذا المستند أو الرمز.",
                null, null, false, null, null, null, null, null, null, uploadedSha);
        }

        var profile = await _db.UserSignatureProfiles.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == sig.SigningProfileId, cancellationToken);
        var currentCertStatus = profile?.CertificateStatus;

        if (pdfBytes is { Length: > 0 })
        {
            var shaMatches = string.Equals(uploadedSha, sig.DocumentSha256, StringComparison.OrdinalIgnoreCase);
            bool cryptoValid = false;
            try
            {
                using var ecdsa = ECDsa.Create();
                ecdsa.ImportFromPem(sig.SignerPublicKeyPemSnapshot);
                var sigBytes = Convert.FromBase64String(sig.SignatureBase64);
                cryptoValid = ecdsa.VerifyData(pdfBytes, sigBytes, HashAlgorithmName.SHA256);
            }
            catch
            {
                cryptoValid = false;
            }

            if (!shaMatches || !cryptoValid)
            {
                return new VerifySignatureResponseDto(
                    false, true, "TAMPERED_CONTENT",
                    "تحذير: تم تعديل محتوى الملف بعد التوقيع!",
                    sig.Status, currentCertStatus, false,
                    sig.SignerNameSnapshotAr, sig.SignerTitleSnapshotAr, sig.ActingForNameSnapshotAr,
                    sig.CertificateSerialSnapshot, new DateTimeOffset(sig.SignedAtUtc, TimeSpan.Zero),
                    sig.SignedHijriDate, uploadedSha);
            }
        }

        if (sig.Status == DigitalSignatureStatus.RevokedByReissue)
        {
            return new VerifySignatureResponseDto(
                false, false, "SIGNATURE_REVOKED_BY_REISSUE",
                $"التوقيع مبطل لأغراض إعادة الإصدار ({sig.RevocationReasonAr ?? "نسخة مصححة"}).",
                sig.Status, currentCertStatus, false,
                sig.SignerNameSnapshotAr, sig.SignerTitleSnapshotAr, sig.ActingForNameSnapshotAr,
                sig.CertificateSerialSnapshot, new DateTimeOffset(sig.SignedAtUtc, TimeSpan.Zero),
                sig.SignedHijriDate, sig.DocumentSha256);
        }

        var revokedBeforeSigning = profile?.RevokedAtUtc is not null && profile.RevokedAtUtc.Value <= sig.SignedAtUtc;
        if (revokedBeforeSigning)
        {
            return new VerifySignatureResponseDto(
                false, false, "CERT_REVOKED_BEFORE_SIGNING",
                "شهادة التوقيع كانت مسحوبة قبل تاريخ إنشاء هذا التوقيع!",
                sig.Status, currentCertStatus, false,
                sig.SignerNameSnapshotAr, sig.SignerTitleSnapshotAr, sig.ActingForNameSnapshotAr,
                sig.CertificateSerialSnapshot, new DateTimeOffset(sig.SignedAtUtc, TimeSpan.Zero),
                sig.SignedHijriDate, sig.DocumentSha256);
        }

        if (currentCertStatus == SignatureCertificateStatus.Revoked)
        {
            return new VerifySignatureResponseDto(
                true, false, "VALID_HISTORICAL_CERT_REVOKED_LATER",
                "توقيع سليم تاريخياً وقت التوقيع — ملاحظة: شهادة التوقيع مسحوبة وقت الفحص / بعد التوقيع.",
                sig.Status, currentCertStatus, true,
                sig.SignerNameSnapshotAr, sig.SignerTitleSnapshotAr, sig.ActingForNameSnapshotAr,
                sig.CertificateSerialSnapshot, new DateTimeOffset(sig.SignedAtUtc, TimeSpan.Zero),
                sig.SignedHijriDate, sig.DocumentSha256);
        }

        return new VerifySignatureResponseDto(
            true, false, "VALID_SIGNATURE",
            "توقيع إلكتروني سليم ومعتمد 100%",
            sig.Status, currentCertStatus, true,
            sig.SignerNameSnapshotAr, sig.SignerTitleSnapshotAr, sig.ActingForNameSnapshotAr,
            sig.CertificateSerialSnapshot, new DateTimeOffset(sig.SignedAtUtc, TimeSpan.Zero),
            sig.SignedHijriDate, sig.DocumentSha256);
    }

    private async Task<ECDsa> VerifyPinAndUnlockKeyAsync(UserSignatureProfile profile, string signingPin, DateTime utcNow, CancellationToken ct)
    {
        if (!profile.IsSigningEnabled)
        {
            throw new DomainRuleException("BR-SIGN-DISABLED", "التوقيع الإلكتروني غير مفعّل لهذا الحساب.");
        }

        if (profile.CertificateStatus == SignatureCertificateStatus.Revoked)
        {
            throw new DomainRuleException("BR-SIGN-REVOKED", "تم سحب وإيقاف شهادة التوقيع الإلكتروني ولا يمكن إصدار توقيعات جديدة.");
        }

        if (profile.CertificateStatus is SignatureCertificateStatus.Suspended or SignatureCertificateStatus.PendingSetup)
        {
            throw new DomainRuleException("BR-SIGN-STATUS", "شهادة التوقيع الإلكتروني موقوفة أو بانتظار التفعيل.");
        }

        if (profile.ExpiresAtUtc <= utcNow)
        {
            throw new DomainRuleException("BR-SIGN-EXPIRED", "انتهت صلاحية شهادة التوقيع الإلكتروني؛ راجع مسؤول النظام لتجديدها.");
        }

        if (profile.CertificateStatus == SignatureCertificateStatus.Locked &&
            profile.PinLockoutEndUtc.HasValue && profile.PinLockoutEndUtc.Value <= utcNow)
        {
            profile.ResetFailedPin();
        }

        if (profile.IsPinLockedOut(utcNow) || profile.CertificateStatus == SignatureCertificateStatus.Locked)
        {
            throw new DomainRuleException("BR-PIN-LOCKED", "تم قفل رمز التوقيع مؤقتاً بعد 5 محاولات خاطئة. راجع مسؤول تقنية المعلومات.");
        }

        if (profile.MustChangeSigningPin)
        {
            throw new DomainRuleException("BR-PIN-MUST-CHANGE", "يجب تغيير رمز التوقيع المؤقت (Signing PIN) أولاً من ملفك الشخصي قبل التوقيع.");
        }

        var trimmedPin = (signingPin ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(trimmedPin)
            || !_passwordHasher.VerifyPassword(trimmedPin, profile.SigningPinHash, profile.SigningPinSalt))
        {
            profile.RecordFailedPin(utcNow);
            await RecordPinFailureAuditAsync(profile.UserId, profile.FailedPinAttempts >= 5, utcNow, ct);
            await _db.SaveChangesAsync(ct);
            throw new DomainRuleException("BR-PIN-INVALID", "رمز التوقيع الشخصي (Signing PIN) غير صحيح.");
        }

        profile.ResetFailedPin();
        var pkcs8 = UnwrapPrivateKeyWithPin(profile.EncryptedPrivateKeyBlob, trimmedPin, profile.CertificateSerial);
        var ecdsa = ECDsa.Create();
        ecdsa.ImportPkcs8PrivateKey(pkcs8, out _);
        return ecdsa;
    }

    private async Task<(string? ActingForName, Guid? DelegationId)> ResolveDelegationAsync(
        Guid signerUserId,
        Guid? actingForUserId,
        Guid targetDepartmentId,
        DateTime utcNow,
        CancellationToken ct)
    {
        if (!actingForUserId.HasValue || actingForUserId.Value == signerUserId)
        {
            return (null, null);
        }

        var delegation = await _db.AuthorityDelegations
            .AsNoTracking()
            .FirstOrDefaultAsync(d =>
                d.DelegateUserId == signerUserId &&
                d.DelegatorUserId == actingForUserId.Value &&
                d.DepartmentId == targetDepartmentId &&
                d.IncludesSigningAuthority &&
                !d.IsCancelled &&
                d.StartDateUtc <= utcNow &&
                d.EndDateUtc >= utcNow,
                ct)
            ?? throw new DomainRuleException("BR-DELEGATION-INVALID", "لا يوجد تفويض سارٍ يخولك بالتوقيع بالإنابة عن هذا المسؤول ضمن هذه الإدارة.");

        var delegator = await _db.Users.AsNoTracking()
            .Where(u => u.Id == actingForUserId.Value && u.IsActive && !u.IsDeleted && u.Employee.IsActive)
            .Select(u => new { u.Id, u.Employee.FullNameAr })
            .FirstOrDefaultAsync(ct)
            ?? throw new DomainRuleException("BR-DELEGATION-INVALID", "حساب المسؤول الموكِّل غير نشط.");

        var delegatorProfile = await _db.UserSignatureProfiles.AsNoTracking()
            .FirstOrDefaultAsync(p => p.UserId == delegator.Id, ct);
        if (delegatorProfile is null || !delegatorProfile.IsSigningEnabled || delegatorProfile.CertificateStatus == SignatureCertificateStatus.Revoked)
        {
            throw new DomainRuleException("BR-DELEGATION-INVALID", "شهادة التوقيع الإلكتروني للمسؤول الموكِّل غير مفعلة أو مسحوبة.");
        }

        return (delegator.FullNameAr, delegation.Id);
    }

    private async Task SyncSignPermissionOverrideAsync(Guid userId, bool grant, DateTime utcNow, Guid actorId, CancellationToken ct)
    {
        var signPerm = await _db.Permissions.AsNoTracking().FirstOrDefaultAsync(p => p.Code == "Correspondence.Sign", ct);
        if (signPerm is null) return;

        var existing = await _db.UserPermissionOverrides
            .FirstOrDefaultAsync(o => o.UserId == userId && o.PermissionId == signPerm.Id, ct);

        if (existing is null)
        {
            if (grant)
            {
                _db.UserPermissionOverrides.Add(new UserPermissionOverride(
                    userId, signPerm.Id, true, "منح تلقائي عند تفعيل شهادة التوقيع الإلكتروني", actorId, utcNow));
            }
        }
        else
        {
            _db.UserPermissionOverrides.Remove(existing);
            _db.UserPermissionOverrides.Add(new UserPermissionOverride(
                userId, signPerm.Id, grant, grant ? "تفعيل صلاحية التوقيع الإلكتروني" : "سحب صلاحية التوقيع الإلكتروني", actorId, utcNow));
        }
    }

    private Task RecordPinFailureAuditAsync(Guid userId, bool lockedNow, DateTime utcNow, CancellationToken _)
    {
        _db.AuditLogs.Add(new AuditLog(
            utcNow, userId, null, null, _currentUser.IpAddress,
            lockedNow ? "SigningPinLockout" : "SigningPinFailed",
            nameof(UserSignatureProfile), userId.ToString(), null, null, null,
            lockedNow ? "قفل رمز التوقيع الإلكتروني بعد 5 محاولات خاطئة" : "إدخال خاطئ لرمز التوقيع الإلكتروني"));

        if (lockedNow)
        {
            _db.OutboxMessages.Add(new OutboxMessage(
                utcNow,
                "SecurityPinLockout",
                JsonSerializer.Serialize(new
                {
                    TargetUserId = userId.ToString(),
                    BroadcastToItAdmins = true,
                    category = "SecurityPinLockout",
                    userId = userId.ToString(),
                    message = "تم قفل رمز التوقيع الإلكتروني بعد 5 محاولات خاطئة.",
                    occurredAtUtc = utcNow
                })));
        }

        return Task.CompletedTask;
    }

    private static string ValidateAndNormalizePin(string? pin)
    {
        var p = (pin ?? string.Empty).Trim();
        if (p.Length is < 6 or > 12)
        {
            throw new DomainRuleException("BR-PIN-LENGTH", "رمز التوقيع الشخصي (Signing PIN) يجب أن يتكون من 6 إلى 12 خانة.");
        }
        return p;
    }

    private static string GenerateCertificateSerial(short hijriYear)
    {
        var hex = Convert.ToHexString(RandomNumberGenerator.GetBytes(3));
        return $"TRSL-CERT-{hijriYear}-{hex}";
    }

    private static (string PublicKeyPem, byte[] Pkcs8PrivateKey) GenerateEcdsaP256KeyPair()
    {
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        return (ecdsa.ExportSubjectPublicKeyInfoPem(), ecdsa.ExportPkcs8PrivateKey());
    }

    private byte[] DeriveKeyFromPin(string pin, string certSerial, byte[] salt)
    {
        var combined = Encoding.UTF8.GetBytes($"{pin}:{certSerial}:{Convert.ToBase64String(_masterKey)}");
        return Rfc2898DeriveBytes.Pbkdf2(combined, salt, 60_000, HashAlgorithmName.SHA256, 32);
    }

    private byte[] WrapPrivateKeyWithPin(byte[] pkcs8PrivateKey, string pin, string certSerial)
    {
        var salt = RandomNumberGenerator.GetBytes(KeySaltSize);
        var kek = DeriveKeyFromPin(pin, certSerial, salt);
        var nonce = RandomNumberGenerator.GetBytes(AesNonceSize);
        var cipher = new byte[pkcs8PrivateKey.Length];
        var tag = new byte[AesTagSize];

        using (var aes = new AesGcm(kek, AesTagSize))
        {
            aes.Encrypt(nonce, pkcs8PrivateKey, cipher, tag, Encoding.UTF8.GetBytes(certSerial));
        }

        var output = new byte[1 + KeySaltSize + AesNonceSize + AesTagSize + cipher.Length];
        output[0] = BlobVersion;
        Buffer.BlockCopy(salt, 0, output, 1, KeySaltSize);
        Buffer.BlockCopy(nonce, 0, output, 1 + KeySaltSize, AesNonceSize);
        Buffer.BlockCopy(tag, 0, output, 1 + KeySaltSize + AesNonceSize, AesTagSize);
        Buffer.BlockCopy(cipher, 0, output, 1 + KeySaltSize + AesNonceSize + AesTagSize, cipher.Length);
        return output;
    }

    private byte[] UnwrapPrivateKeyWithPin(byte[] wrappedBlob, string pin, string certSerial)
    {
        var minLen = 1 + KeySaltSize + AesNonceSize + AesTagSize;
        if (wrappedBlob.Length <= minLen || wrappedBlob[0] != BlobVersion)
        {
            throw new DomainRuleException("BR-PKI-CORRUPT", "تنسيق المفتاح الخاص المشفر غير صالح.");
        }

        var salt = wrappedBlob.AsSpan(1, KeySaltSize).ToArray();
        var nonce = wrappedBlob.AsSpan(1 + KeySaltSize, AesNonceSize);
        var tag = wrappedBlob.AsSpan(1 + KeySaltSize + AesNonceSize, AesTagSize);
        var cipher = wrappedBlob.AsSpan(minLen);
        var kek = DeriveKeyFromPin(pin, certSerial, salt);
        var plain = new byte[cipher.Length];

        try
        {
            using var aes = new AesGcm(kek, AesTagSize);
            aes.Decrypt(nonce, cipher, tag, plain, Encoding.UTF8.GetBytes(certSerial));
            return plain;
        }
        catch (CryptographicException)
        {
            throw new DomainRuleException("BR-PKI-KEY-ERROR", "تعذر فك تغليف المفتاح الخاص للتوقيع؛ قد يكون الرمز غير مطابق أو تغير مفتاح الخادم الرئيسي.");
        }
    }

    private string ComputeAuthorityCaSeal(Guid sigId, string docSha256, string certSerial, DateTime utcNow)
    {
        var sealKey = HKDF.DeriveKey(HashAlgorithmName.SHA256, _masterKey, 32, info: Encoding.UTF8.GetBytes("Tarasol-Authority-CA-Seal-v1"));
        var msg = Encoding.UTF8.GetBytes($"{sigId:N}|{docSha256}|{certSerial}|{utcNow:O}");
        return Convert.ToBase64String(HMACSHA256.HashData(sealKey, msg));
    }

    private static byte[] ConvertSignatureToTransparentPng(byte[] rawBytes)
    {
        using var bmp = SKBitmap.Decode(rawBytes)
            ?? throw new DomainRuleException("BR-SIGN-IMG-INVALID", "تعذر قراءة صورة التوقيع؛ تأكد من رفع صورة PNG أو JPEG صالحة.");

        var maxW = 540;
        var maxH = 220;
        var scale = Math.Min(1.0f, Math.Min((float)maxW / bmp.Width, (float)maxH / bmp.Height));
        var targetW = Math.Max(16, (int)Math.Round(bmp.Width * scale));
        var targetH = Math.Max(16, (int)Math.Round(bmp.Height * scale));

        using var scaled = bmp.Resize(new SKImageInfo(targetW, targetH, SKColorType.Rgba8888, SKAlphaType.Unpremul), new SKSamplingOptions(SKFilterMode.Linear))
            ?? bmp.Copy();

        using var result = new SKBitmap(scaled.Width, scaled.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        for (var y = 0; y < scaled.Height; y++)
        {
            for (var x = 0; x < scaled.Width; x++)
            {
                var px = scaled.GetPixel(x, y);
                if (px.Alpha < 10)
                {
                    result.SetPixel(x, y, new SKColor(0, 0, 0, 0));
                    continue;
                }

                // Strip bright paper background while keeping ink strokes crisp
                var lum = (px.Red * 299 + px.Green * 587 + px.Blue * 114) / 1000;
                if (lum >= 225)
                {
                    result.SetPixel(x, y, new SKColor(0, 0, 0, 0));
                }
                else if (lum >= 185)
                {
                    var fadeAlpha = (byte)Math.Clamp((225 - lum) * 6, 0, px.Alpha);
                    result.SetPixel(x, y, new SKColor(px.Red, px.Green, px.Blue, fadeAlpha));
                }
                else
                {
                    result.SetPixel(x, y, px);
                }
            }
        }

        using var img = SKImage.FromBitmap(result);
        using var data = img.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    private static byte[] NormalizeStampPng(byte[] rawBytes)
    {
        using var bmp = SKBitmap.Decode(rawBytes)
            ?? throw new DomainRuleException("BR-STAMP-IMG-INVALID", "صورة الختم غير صالحة.");
        var scale = Math.Min(1.0f, Math.Min(320f / bmp.Width, 320f / bmp.Height));
        var w = Math.Max(32, (int)Math.Round(bmp.Width * scale));
        var h = Math.Max(32, (int)Math.Round(bmp.Height * scale));
        using var scaled = bmp.Resize(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul), new SKSamplingOptions(SKFilterMode.Linear))
            ?? bmp.Copy();
        using var img = SKImage.FromBitmap(scaled);
        using var data = img.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    private sealed record RenderedSignerBlock(
        string SignerNameAr,
        string SignerTitleAr,
        string? ActingForNameAr,
        string CertificateSerial,
        string SignedHijriDate,
        byte[]? VisualSignaturePng,
        byte[]? OfficialStampPng);

    private static byte[] BuildSignedLetterPdf(
        Guid sigId,
        AuthorityBrandingDto branding,
        BrandingLogoResult logo,
        string departmentNameAr,
        string registryNumber,
        string hijriDateText,
        string gregorianDateText,
        int attachmentsCount,
        string recipientTitleAr,
        string subjectAr,
        string bodyText,
        string? signatureClosingAr,
        string? customRightHeader,
        string? customLeftHeader,
        string? customFooterText,
        IReadOnlyList<RenderedSignerBlock> signers,
        byte[] qrPng,
        byte[] code128Png)
    {
        QuestPdfResourceRegistry.EnsureInitialized();
        var primary = branding.PrimaryColorHex;
        var deep = branding.DeepColorHex;

        var headerCtx = new OfficialHeaderContext(
            GroupNameAr: departmentNameAr,
            ReferenceNumber: registryNumber,
            HijriDateText: hijriDateText,
            GregorianDateText: gregorianDateText,
            AttachmentsCount: attachmentsCount,
            CustomRightHeader: customRightHeader,
            CustomLeftHeader: customLeftHeader,
            CompactA5: false,
            ShowFullLetterhead: true);

        var pdfDoc = QuestPDF.Fluent.Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.MarginHorizontal(34);
                page.MarginVertical(28);
                page.ContentFromRightToLeft();
                page.PageColor(Colors.White);
                page.DefaultTextStyle(t => t.FontFamily("Amiri").FontSize(12.5f).FontColor("#17202A"));

                OfficialDocumentTemplateBuilder.RenderPdfBackgroundWatermarks(
                    page, branding, logo, tiledGridPng: null, fallbackWatermarkText: null, cleanOfficialDelivery: true, isMinimalFooter: true);

                page.Header().PaddingBottom(10).Column(hdr =>
                {
                    OfficialDocumentTemplateBuilder.RenderPdfHeader(hdr, branding, logo, headerCtx);
                });

                page.Content().PaddingVertical(8).Column(col =>
                {
                    col.Spacing(10);
                    col.Item().Text(recipientTitleAr).FontFamily("Amiri").FontSize(14).Bold().FontColor("#111827");
                    col.Item().PaddingBottom(4).Text($"الموضوع: {subjectAr}").FontFamily("Amiri").FontSize(13.5f).Bold().FontColor(primary);

                    foreach (var p in (bodyText ?? string.Empty).Replace("\r\n", "\n").Split('\n'))
                    {
                        if (string.IsNullOrWhiteSpace(p)) col.Item().Height(6);
                        else col.Item().Text(p).FontFamily("Amiri").FontSize(12.5f).LineHeight(1.6f);
                    }

                    if (!string.IsNullOrWhiteSpace(signatureClosingAr))
                    {
                        col.Item().PaddingTop(8).Text(signatureClosingAr).FontFamily("Amiri").FontSize(12).Bold().FontColor(deep);
                    }

                    col.Item().PaddingTop(18).Row(sigRow =>
                    {
                        sigRow.ConstantItem(150).Column(vc =>
                        {
                            vc.Item().Height(68).Image(qrPng).FitArea();
                            vc.Item().PaddingTop(4).Height(24).Image(code128Png).FitArea();
                            vc.Item().PaddingTop(2).Text($"PKI: {signers[0].CertificateSerial}").FontFamily("Alexandria").FontSize(6.5f).FontColor("#475569");
                        });

                        sigRow.RelativeItem().AlignLeft().Column(sc =>
                        {
                            foreach (var s in signers)
                            {
                                sc.Item().Row(sr =>
                                {
                                    if (s.OfficialStampPng is { Length: > 0 })
                                    {
                                        sr.ConstantItem(72).Height(68).AlignMiddle().Image(s.OfficialStampPng).FitArea();
                                    }
                                    sr.RelativeItem().AlignCenter().Column(c =>
                                    {
                                        if (!string.IsNullOrWhiteSpace(s.ActingForNameAr))
                                        {
                                            c.Item().AlignCenter().Text($"توقيع بالإنابة عن: {s.ActingForNameAr}").FontFamily("Alexandria").FontSize(9.5f).Bold().FontColor(primary);
                                        }
                                        c.Item().AlignCenter().Text(s.SignerTitleAr).FontFamily("Amiri").FontSize(12).Bold().FontColor(deep);
                                        if (s.VisualSignaturePng is { Length: > 0 })
                                        {
                                            c.Item().PaddingVertical(3).Height(44).AlignCenter().Image(s.VisualSignaturePng).FitArea();
                                        }
                                        c.Item().AlignCenter().Text(s.SignerNameAr).FontFamily("Amiri").FontSize(12).Bold().FontColor("#111827");
                                        c.Item().AlignCenter().Text($"معتمد إلكترونياً | {s.SignedHijriDate} هـ").FontFamily("Alexandria").FontSize(7.5f).FontColor("#64748B");
                                    });
                                });
                            }
                        });
                    });
                });

                page.Footer().Element(f =>
                    OfficialDocumentTemplateBuilder.RenderPdfFooter(
                        f,
                        branding,
                        customFooterText,
                        $"وثيقة موقعة تشفيرياً ECDSA P-256 | REF:{sigId:N}",
                        includePageNumbers: true));
            });
        });

        pdfDoc.WithMetadata(new DocumentMetadata
        {
            Title = subjectAr,
            Author = signers[0].CertificateSerial,
            Creator = "Tarasol PKI Signing Engine",
            Keywords = $"TarasolSigId={sigId:N}; Cert={signers[0].CertificateSerial}"
        });

        return pdfDoc.GeneratePdf();
    }

    private static byte[] BuildCountersignedAttachmentPdf(
        Guid sigId,
        AuthorityBrandingDto branding,
        BrandingLogoResult logo,
        byte[] origPdfBytes,
        string origName,
        string hijriDateText,
        string gregorianDateText,
        IReadOnlyList<RenderedSignerBlock> signers,
        byte[] qrPng)
    {
        QuestPdfResourceRegistry.EnsureInitialized();
        var primary = branding.PrimaryColorHex;
        var deep = branding.DeepColorHex;
        var renderedPages = new List<(byte[] PngBytes, float WidthPt, float HeightPt)>();

        if (OperatingSystem.IsWindows() || OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
        {
            try
            {
                var count = PDFtoImage.Conversion.GetPageCount(origPdfBytes);
                if (count < 1)
                {
                    throw new DomainRuleException("BR-SIGN-RENDER", "تعذر قراءة صفحات المستند الأصلي لتضمين محضر التوقيع.");
                }
                for (var i = 0; i < count; i++)
                {
                    using var bmp = PDFtoImage.Conversion.ToImage(origPdfBytes, new Index(i), null, new PDFtoImage.RenderOptions(Dpi: 165));
                    using var img = SKImage.FromBitmap(bmp);
                    using var data = img.Encode(SKEncodedImageFormat.Png, 90);
                    renderedPages.Add((data.ToArray(), bmp.Width * 72f / 165f, bmp.Height * 72f / 165f));
                }
            }
            catch (DomainRuleException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new DomainRuleException("BR-SIGN-RENDER", $"تعذر معالجة صفحات المستند الأصلي لتضمين محضر التوقيع؛ تم إلغاء العملية حفاظاً على سلامة الوثيقة. ({ex.GetType().Name})");
            }
        }

        if (renderedPages.Count == 0)
        {
            throw new DomainRuleException("BR-SIGN-RENDER", "تعذر تجهيز صفحات المستند الأصلي للتوقيع الإلكتروني.");
        }

        var headerCtx = new OfficialHeaderContext(
            SubTitleAr: $"محضر التوقيع والاعتماد الإلكتروني (PKI ECDSA P-256) — {origName}",
            ReferenceNumber: sigId.ToString("N")[..12].ToUpperInvariant(),
            HijriDateText: hijriDateText,
            GregorianDateText: gregorianDateText,
            ShowFullLetterhead: true);

        var pdfDoc = QuestPDF.Fluent.Document.Create(container =>
        {
            foreach (var p in renderedPages)
            {
                container.Page(page =>
                {
                    page.Size(p.WidthPt, p.HeightPt, Unit.Point);
                    page.Margin(0);
                    page.Content().Image(p.PngBytes).FitArea();
                });
            }

            // Dedicated cryptographically bound signature endorsement page with shared official letterhead
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(30);
                page.ContentFromRightToLeft();
                page.DefaultTextStyle(t => t.FontFamily("Alexandria").FontSize(10).FontColor("#17202A"));

                OfficialDocumentTemplateBuilder.RenderPdfBackgroundWatermarks(
                    page, branding, logo, tiledGridPng: null, fallbackWatermarkText: null, cleanOfficialDelivery: true, isMinimalFooter: true);

                page.Header().PaddingBottom(8).Column(hdr =>
                {
                    OfficialDocumentTemplateBuilder.RenderPdfHeader(hdr, branding, logo, headerCtx);
                });

                page.Content().PaddingVertical(12).Column(col =>
                {
                    col.Spacing(12);
                    col.Item().AlignLeft().Height(60).Image(qrPng).FitArea();
                    foreach (var s in signers)
                    {
                        col.Item().Border(1).BorderColor("#D1D5DB").Background("#FBF9F5").Padding(12).Row(r =>
                        {
                            r.RelativeItem().Column(info =>
                            {
                                info.Item().Text($"الموقّع: {s.SignerNameAr} — {s.SignerTitleAr}").Bold().FontSize(11).FontColor(deep);
                                if (!string.IsNullOrWhiteSpace(s.ActingForNameAr))
                                {
                                    info.Item().Text($"الصفة النيابية: توقيع بالإنابة عن {s.ActingForNameAr}").FontColor(primary);
                                }
                                info.Item().Text($"رقم الشهادة: {s.CertificateSerial} | التاريخ الهجري: {s.SignedHijriDate}").FontSize(9).FontColor("#4B5563");
                            });
                            if (s.VisualSignaturePng is { Length: > 0 })
                            {
                                r.ConstantItem(130).Height(52).AlignMiddle().Image(s.VisualSignaturePng).FitArea();
                            }
                            if (s.OfficialStampPng is { Length: > 0 })
                            {
                                r.ConstantItem(64).Height(64).AlignMiddle().Image(s.OfficialStampPng).FitArea();
                            }
                        });
                    }
                });

                page.Footer().Element(f =>
                    OfficialDocumentTemplateBuilder.RenderPdfFooter(
                        f, branding, null, $"TarasolSigId={sigId:N} | ECDSA-P256-SHA256", includePageNumbers: true));
            });
        });

        pdfDoc.WithMetadata(new DocumentMetadata
        {
            Title = origName,
            Author = signers[^1].CertificateSerial,
            Creator = "Tarasol PKI Countersignature",
            Keywords = $"TarasolSigId={sigId:N}; Cert={signers[^1].CertificateSerial}"
        });

        return pdfDoc.GeneratePdf();
    }
}
