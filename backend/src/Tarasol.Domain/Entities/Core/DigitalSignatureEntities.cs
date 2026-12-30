using Tarasol.Domain.Common;
using Tarasol.Domain.Entities.Dms;
using Tarasol.Domain.Entities.Iam;
using Tarasol.Domain.Enums;

namespace Tarasol.Domain.Entities.Core;

public class DigitalSignature : AuditableEntity
{
    protected DigitalSignature() { }

    public DigitalSignature(
        Guid id,
        Guid? correspondenceId,
        Guid? attachmentId,
        Guid signerUserId,
        Guid signingProfileId,
        string certificateSerialSnapshot,
        string signerPublicKeyPemSnapshot,
        string signerNameSnapshotAr,
        string signerTitleSnapshotAr,
        byte signingAuthorityLevelSnapshot,
        Guid? actingForUserId,
        string? actingForNameSnapshotAr,
        Guid? delegationId,
        string documentSha256,
        string signatureAlgorithm,
        string signatureBase64,
        string authorityCaSealBase64,
        string signedQrPayload,
        DateTime signedAtUtc,
        string signedHijriDate,
        string? signedStoragePath = null)
    {
        Id = id;
        CorrespondenceId = correspondenceId;
        AttachmentId = attachmentId;
        SignerUserId = signerUserId;
        SigningProfileId = signingProfileId;
        CertificateSerialSnapshot = certificateSerialSnapshot;
        SignerPublicKeyPemSnapshot = signerPublicKeyPemSnapshot;
        SignerNameSnapshotAr = signerNameSnapshotAr;
        SignerTitleSnapshotAr = signerTitleSnapshotAr;
        SigningAuthorityLevelSnapshot = signingAuthorityLevelSnapshot;
        ActingForUserId = actingForUserId;
        ActingForNameSnapshotAr = actingForNameSnapshotAr;
        DelegationId = delegationId;
        DocumentSha256 = documentSha256.ToUpperInvariant();
        SignatureAlgorithm = signatureAlgorithm;
        SignatureBase64 = signatureBase64;
        AuthorityCaSealBase64 = authorityCaSealBase64;
        SignedQrPayload = signedQrPayload;
        SignedAtUtc = signedAtUtc;
        SignedHijriDate = signedHijriDate;
        SignedStoragePath = signedStoragePath;
        Status = DigitalSignatureStatus.Valid;
        MarkCreated(signedAtUtc, signerUserId);
    }

    public Guid? CorrespondenceId { get; private set; }
    public Guid? AttachmentId { get; private set; }
    public string? SignedStoragePath { get; private set; }
    public Guid SignerUserId { get; private set; }
    public Guid SigningProfileId { get; private set; }
    public string CertificateSerialSnapshot { get; private set; } = string.Empty;
    public string SignerPublicKeyPemSnapshot { get; private set; } = string.Empty;
    public string SignerNameSnapshotAr { get; private set; } = string.Empty;
    public string SignerTitleSnapshotAr { get; private set; } = string.Empty;
    public byte SigningAuthorityLevelSnapshot { get; private set; }
    public Guid? ActingForUserId { get; private set; }
    public string? ActingForNameSnapshotAr { get; private set; }
    public Guid? DelegationId { get; private set; }

    public string DocumentSha256 { get; private set; } = string.Empty;
    public string SignatureAlgorithm { get; private set; } = "ECDSA-P256-SHA256";
    public string SignatureBase64 { get; private set; } = string.Empty;
    public string AuthorityCaSealBase64 { get; private set; } = string.Empty;
    public string SignedQrPayload { get; private set; } = string.Empty;

    public DateTime SignedAtUtc { get; private set; }
    public string SignedHijriDate { get; private set; } = string.Empty;
    public DigitalSignatureStatus Status { get; private set; } = DigitalSignatureStatus.Valid;
    public DateTime? RevokedAtUtc { get; private set; }
    public string? RevocationReasonAr { get; private set; }

    public Attachment? Attachment { get; private set; }

    public void MarkRevokedByReissue(string reasonAr, DateTime utcNow, Guid actorUserId)
    {
        Status = DigitalSignatureStatus.RevokedByReissue;
        RevokedAtUtc = utcNow;
        RevocationReasonAr = reasonAr.Trim();
        MarkUpdated(utcNow, actorUserId);
    }
}

public class AuthorityDelegation : AuditableEntity
{
    protected AuthorityDelegation() { }

    public AuthorityDelegation(
        Guid delegatorUserId,
        Guid delegateUserId,
        Guid departmentId,
        DateTime startDateUtc,
        DateTime endDateUtc,
        bool includesSigningAuthority,
        string reasonAr,
        DateTime utcNow,
        Guid actorUserId,
        bool includesRoutingReply = true)
    {
        DelegatorUserId = delegatorUserId;
        DelegateUserId = delegateUserId;
        DepartmentId = departmentId;
        StartDateUtc = startDateUtc;
        EndDateUtc = endDateUtc;
        IncludesSigningAuthority = includesSigningAuthority;
        IncludesRoutingReply = includesRoutingReply;
        ReasonAr = reasonAr.Trim();
        IsCancelled = false;
        MarkCreated(utcNow, actorUserId);
    }

    public Guid DelegatorUserId { get; private set; }
    public Guid DelegateUserId { get; private set; }
    public Guid DepartmentId { get; private set; }
    public DateTime StartDateUtc { get; private set; }
    public DateTime EndDateUtc { get; private set; }
    public bool IncludesSigningAuthority { get; private set; }
    public bool IncludesRoutingReply { get; private set; } = true;
    public string ReasonAr { get; private set; } = string.Empty;
    public bool IsCancelled { get; private set; }
    public DateTime? CancelledAtUtc { get; private set; }

    public Department Department { get; private set; } = null!;

    public bool IsCurrentlyActive(DateTime utcNow) =>
        !IsCancelled && StartDateUtc <= utcNow && EndDateUtc >= utcNow;

    public void Cancel(DateTime utcNow, Guid actorUserId)
    {
        IsCancelled = true;
        CancelledAtUtc = utcNow;
        MarkUpdated(utcNow, actorUserId);
    }
}
