using Tarasol.Domain.Enums;

namespace Tarasol.Application.Common.Interfaces;

public sealed record OfficialStampDto(
    Guid Id,
    string Code,
    string NameAr,
    Guid? DepartmentId,
    string? DepartmentNameAr,
    bool IsActive,
    string ImageUrl);

public sealed record AvailableDelegationDto(
    Guid DelegationId,
    Guid DelegatorUserId,
    string DelegatorNameAr,
    string DelegatorTitleAr,
    DateTimeOffset StartDateUtc,
    DateTimeOffset EndDateUtc);

public sealed record MySignatureProfileDto(
    bool IsSigningEnabled,
    byte SigningAuthorityLevel,
    string PrintedTitleAr,
    Guid? OfficialStampId,
    string? OfficialStampNameAr,
    bool HasVisualSignature,
    string? CertificateSerial,
    SignatureCertificateStatus CertificateStatus,
    bool MustChangeSigningPin,
    int FailedPinAttempts,
    DateTimeOffset? PinLockoutEndUtc,
    DateTimeOffset? IssuedAtUtc,
    DateTimeOffset? ExpiresAtUtc,
    DateTimeOffset? RevokedAtUtc,
    string? RevocationReasonAr,
    IReadOnlyList<AvailableDelegationDto> ActiveDelegations);

public sealed record AdminSignatureProfileSummaryDto(
    Guid UserId,
    string Username,
    string FullNameAr,
    string DepartmentNameAr,
    bool IsSigningEnabled,
    byte SigningAuthorityLevel,
    string PrintedTitleAr,
    Guid? OfficialStampId,
    string? OfficialStampNameAr,
    bool HasVisualSignature,
    string CertificateSerial,
    SignatureCertificateStatus CertificateStatus,
    bool MustChangeSigningPin,
    DateTimeOffset? IssuedAtUtc,
    DateTimeOffset? ExpiresAtUtc,
    DateTimeOffset? RevokedAtUtc,
    string? RevocationReasonAr,
    int FailedPinAttempts = 0,
    DateTimeOffset? PinLockoutEndUtc = null);

public sealed record ProvisionSignatureProfileCommand(
    Guid UserId,
    bool IsSigningEnabled,
    byte SigningAuthorityLevel,
    string PrintedTitleAr,
    Guid? OfficialStampId,
    string? TemporarySigningPin,
    bool MustChangeSigningPin,
    byte[]? VisualSignatureImageBytes = null);

public sealed record SignLetterCommand(
    Guid? CorrespondenceId,
    Guid? LetterTemplateId,
    string? RecipientTitleAr,
    string? LetterSubjectAr,
    string LetterBody,
    string? SignatureFooterAr,
    string? CustomRightHeader,
    string? CustomLeftHeader,
    string? CustomFooterText,
    string SigningPin,
    Guid? ActingForUserId = null,
    bool IncludeOfficialStamp = true);

public sealed record SignAttachmentCommand(
    Guid AttachmentId,
    string SigningPin,
    Guid? ActingForUserId = null,
    bool IncludeOfficialStamp = true);

public sealed record SignDocumentResponseDto(
    Guid SignatureId,
    Guid? AttachmentId,
    Guid? CorrespondenceId,
    string CertificateSerial,
    string DocumentSha256,
    string SignatureAlgorithm,
    string SignedQrPayload,
    DateTimeOffset SignedAtUtc,
    string SignedHijriDate,
    string MessageAr);

public sealed record DigitalSignatureItemDto(
    Guid Id,
    Guid? CorrespondenceId,
    Guid? AttachmentId,
    string SignerNameAr,
    string SignerTitleAr,
    byte SigningAuthorityLevel,
    string CertificateSerial,
    Guid? ActingForUserId,
    string? ActingForNameAr,
    string DocumentSha256,
    string SignatureAlgorithm,
    DateTimeOffset SignedAtUtc,
    string SignedHijriDate,
    DigitalSignatureStatus Status,
    DateTimeOffset? RevokedAtUtc,
    string? RevocationReasonAr);

public sealed record VerifySignatureResponseDto(
    bool IsValid,
    bool Tampered,
    string StatusCode,
    string MessageAr,
    DigitalSignatureStatus? DocumentSignatureStatus,
    SignatureCertificateStatus? CurrentCertificateStatus,
    bool WasCertificateValidAtSigning,
    string? SignerNameAr,
    string? SignerTitleAr,
    string? ActingForNameAr,
    string? CertificateSerial,
    DateTimeOffset? SignedAtUtc,
    string? SignedHijriDate,
    string? DocumentSha256);

public interface ISignaturePkiService
{
    Task<MySignatureProfileDto> GetMyProfileAsync(Guid userId, CancellationToken cancellationToken = default);
    Task ProvisionOrUpdateUserProfileAsync(ProvisionSignatureProfileCommand command, CancellationToken cancellationToken = default);
    Task UploadMyVisualSignatureAsync(Guid userId, byte[] imageBytes, string fileName, CancellationToken cancellationToken = default);
    Task<byte[]?> GetUserVisualSignaturePngAsync(Guid userId, CancellationToken cancellationToken = default);
    Task ChangeMySigningPinAsync(Guid userId, string currentPin, string newPin, CancellationToken cancellationToken = default);
    Task AdminResetSigningPinAsync(Guid userId, string temporaryPin, CancellationToken cancellationToken = default);
    Task RevokeUserCertificateAsync(Guid userId, string reasonAr, CancellationToken cancellationToken = default);
    Task RenewUserCertificateAsync(Guid userId, string? temporaryPin, CancellationToken cancellationToken = default);

    Task<OfficialStampDto> CreateOfficialStampAsync(string code, string nameAr, Guid? departmentId, byte[] imageBytes, CancellationToken cancellationToken = default);
    Task<byte[]?> GetOfficialStampPngAsync(Guid stampId, CancellationToken cancellationToken = default);
    Task<byte[]?> GetSignedDocumentPdfAsync(Guid signatureId, CancellationToken cancellationToken = default);

    Task<SignDocumentResponseDto> SignLetterAsync(Guid signerUserId, SignLetterCommand command, CancellationToken cancellationToken = default);
    Task<SignDocumentResponseDto> SignExistingAttachmentAsync(Guid signerUserId, SignAttachmentCommand command, CancellationToken cancellationToken = default);
    Task RevokeCorrespondenceSignaturesForReissueAsync(Guid actorUserId, Guid correspondenceId, string reasonAr, CancellationToken cancellationToken = default);
    Task<VerifySignatureResponseDto> VerifyDocumentOrQrAsync(byte[]? pdfBytes, string? qrPayload, CancellationToken cancellationToken = default);
}
