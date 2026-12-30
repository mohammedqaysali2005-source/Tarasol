using Tarasol.Domain.Common;
using Tarasol.Domain.Entities.Config;
using Tarasol.Domain.Enums;

namespace Tarasol.Domain.Entities.Iam;

public class UserSignatureProfile : AuditableEntity
{
    protected UserSignatureProfile() { }

    public UserSignatureProfile(
        Guid userId,
        bool isSigningEnabled,
        byte signingAuthorityLevel,
        string printedTitleAr,
        Guid? officialStampId,
        string certificateSerial,
        SignatureCertificateStatus certificateStatus,
        string publicKeyPem,
        byte[] encryptedPrivateKeyBlob,
        string signingPinHash,
        byte[] signingPinSalt,
        bool mustChangeSigningPin,
        DateTime issuedAtUtc,
        DateTime expiresAtUtc,
        Guid actorUserId)
    {
        UserId = userId;
        IsSigningEnabled = isSigningEnabled;
        SigningAuthorityLevel = Math.Clamp(signingAuthorityLevel, (byte)1, (byte)3);
        PrintedTitleAr = printedTitleAr.Trim();
        OfficialStampId = officialStampId;
        CertificateSerial = certificateSerial.Trim();
        CertificateStatus = certificateStatus;
        PublicKeyPem = publicKeyPem;
        EncryptedPrivateKeyBlob = encryptedPrivateKeyBlob;
        SigningPinHash = signingPinHash;
        SigningPinSalt = signingPinSalt;
        MustChangeSigningPin = mustChangeSigningPin;
        IssuedAtUtc = issuedAtUtc;
        ExpiresAtUtc = expiresAtUtc;
        MarkCreated(issuedAtUtc, actorUserId);
    }

    public Guid UserId { get; private set; }
    public bool IsSigningEnabled { get; private set; }
    public byte SigningAuthorityLevel { get; private set; } = 1;
    public string PrintedTitleAr { get; private set; } = string.Empty;
    public Guid? OfficialStampId { get; private set; }
    public string? VisualSignaturePath { get; private set; }
    public string? VisualSignatureSha256 { get; private set; }

    public string CertificateSerial { get; private set; } = string.Empty;
    public SignatureCertificateStatus CertificateStatus { get; private set; }
    public DateTime? IssuedAtUtc { get; private set; }
    public DateTime? ExpiresAtUtc { get; private set; }
    public DateTime? RevokedAtUtc { get; private set; }
    public string? RevocationReasonAr { get; private set; }

    public string PublicKeyPem { get; private set; } = string.Empty;
    public byte[] EncryptedPrivateKeyBlob { get; private set; } = [];
    public string SigningPinHash { get; private set; } = string.Empty;
    public byte[] SigningPinSalt { get; private set; } = [];
    public bool MustChangeSigningPin { get; private set; }
    public int FailedPinAttempts { get; private set; }
    public DateTime? PinLockoutEndUtc { get; private set; }

    public User User { get; private set; } = null!;
    public OfficialStamp? OfficialStamp { get; private set; }

    public bool IsPinLockedOut(DateTime utcNow) => PinLockoutEndUtc.HasValue && PinLockoutEndUtc.Value > utcNow;

    public void UpdateConfiguration(
        bool isSigningEnabled,
        byte signingAuthorityLevel,
        string printedTitleAr,
        Guid? officialStampId,
        DateTime utcNow,
        Guid actorUserId)
    {
        IsSigningEnabled = isSigningEnabled;
        SigningAuthorityLevel = Math.Clamp(signingAuthorityLevel, (byte)1, (byte)3);
        PrintedTitleAr = printedTitleAr.Trim();
        OfficialStampId = officialStampId;
        if (!isSigningEnabled && CertificateStatus == SignatureCertificateStatus.Active)
        {
            CertificateStatus = SignatureCertificateStatus.Suspended;
        }
        else if (isSigningEnabled && CertificateStatus == SignatureCertificateStatus.Suspended && RevokedAtUtc is null)
        {
            CertificateStatus = SignatureCertificateStatus.Active;
        }
        MarkUpdated(utcNow, actorUserId);
    }

    public void SetVisualSignature(string storagePath, string sha256Hex, DateTime utcNow, Guid actorUserId)
    {
        VisualSignaturePath = storagePath;
        VisualSignatureSha256 = sha256Hex;
        MarkUpdated(utcNow, actorUserId);
    }

    public void UpdatePinAndPrivateKey(
        byte[] encryptedPrivateKeyBlob,
        string signingPinHash,
        byte[] signingPinSalt,
        bool mustChangeSigningPin,
        DateTime utcNow,
        Guid actorUserId)
    {
        EncryptedPrivateKeyBlob = encryptedPrivateKeyBlob;
        SigningPinHash = signingPinHash;
        SigningPinSalt = signingPinSalt;
        MustChangeSigningPin = mustChangeSigningPin;
        FailedPinAttempts = 0;
        PinLockoutEndUtc = null;
        if (IsSigningEnabled && CertificateStatus is SignatureCertificateStatus.Locked or SignatureCertificateStatus.PendingSetup)
        {
            CertificateStatus = SignatureCertificateStatus.Active;
        }
        MarkUpdated(utcNow, actorUserId);
    }

    public void RecordFailedPin(DateTime utcNow, int maxAttempts = 5, int lockoutMinutes = 15)
    {
        FailedPinAttempts++;
        if (FailedPinAttempts >= maxAttempts)
        {
            PinLockoutEndUtc = utcNow.AddMinutes(lockoutMinutes);
            CertificateStatus = SignatureCertificateStatus.Locked;
        }
    }

    public void ResetFailedPin()
    {
        FailedPinAttempts = 0;
        PinLockoutEndUtc = null;
        if (IsSigningEnabled && CertificateStatus == SignatureCertificateStatus.Locked)
        {
            CertificateStatus = SignatureCertificateStatus.Active;
        }
    }

    public void RevokeCertificate(string reasonAr, DateTime utcNow, Guid actorUserId)
    {
        CertificateStatus = SignatureCertificateStatus.Revoked;
        IsSigningEnabled = false;
        RevokedAtUtc = utcNow;
        RevocationReasonAr = reasonAr.Trim();
        MarkUpdated(utcNow, actorUserId);
    }

    public void RenewCertificate(
        string newSerial,
        string publicKeyPem,
        byte[] encryptedPrivateKeyBlob,
        string signingPinHash,
        byte[] signingPinSalt,
        bool mustChangeSigningPin,
        DateTime issuedAtUtc,
        DateTime expiresAtUtc,
        Guid actorUserId)
    {
        CertificateSerial = newSerial;
        CertificateStatus = SignatureCertificateStatus.Active;
        IsSigningEnabled = true;
        RevokedAtUtc = null;
        RevocationReasonAr = null;
        PublicKeyPem = publicKeyPem;
        EncryptedPrivateKeyBlob = encryptedPrivateKeyBlob;
        SigningPinHash = signingPinHash;
        SigningPinSalt = signingPinSalt;
        MustChangeSigningPin = mustChangeSigningPin;
        FailedPinAttempts = 0;
        PinLockoutEndUtc = null;
        IssuedAtUtc = issuedAtUtc;
        ExpiresAtUtc = expiresAtUtc;
        MarkUpdated(issuedAtUtc, actorUserId);
    }
}
