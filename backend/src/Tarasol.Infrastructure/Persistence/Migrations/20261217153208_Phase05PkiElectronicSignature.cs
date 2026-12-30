using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tarasol.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Phase05PkiElectronicSignature : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsSignedImmutable",
                schema: "dms",
                table: "Attachments",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "AuthorityDelegations",
                schema: "core",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    DelegatorUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DelegateUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StartDateUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false),
                    EndDateUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false),
                    IncludesSigningAuthority = table.Column<bool>(type: "bit", nullable: false),
                    ReasonAr = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: false),
                    IsCancelled = table.Column<bool>(type: "bit", nullable: false),
                    CancelledAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: true),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AuthorityDelegations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AuthorityDelegations_Departments_DepartmentId",
                        column: x => x.DepartmentId,
                        principalSchema: "iam",
                        principalTable: "Departments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DigitalSignatures",
                schema: "core",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    CorrespondenceId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    AttachmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    SignedStoragePath = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    SignerUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SigningProfileId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CertificateSerialSnapshot = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    SignerPublicKeyPemSnapshot = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    SignerNameSnapshotAr = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    SignerTitleSnapshotAr = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    SigningAuthorityLevelSnapshot = table.Column<byte>(type: "tinyint", nullable: false),
                    ActingForUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ActingForNameSnapshotAr = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    DelegationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    DocumentSha256 = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    SignatureAlgorithm = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    SignatureBase64 = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    AuthorityCaSealBase64 = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    SignedQrPayload = table.Column<string>(type: "nvarchar(1200)", maxLength: 1200, nullable: false),
                    SignedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false),
                    SignedHijriDate = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Status = table.Column<byte>(type: "tinyint", nullable: false),
                    RevokedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: true),
                    RevocationReasonAr = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DigitalSignatures", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DigitalSignatures_Attachments_AttachmentId",
                        column: x => x.AttachmentId,
                        principalSchema: "dms",
                        principalTable: "Attachments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "OfficialStamps",
                schema: "config",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    Code = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    NameAr = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ImageStoragePath = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Sha256Hash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OfficialStamps", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "UserSignatureProfiles",
                schema: "iam",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IsSigningEnabled = table.Column<bool>(type: "bit", nullable: false),
                    SigningAuthorityLevel = table.Column<byte>(type: "tinyint", nullable: false),
                    PrintedTitleAr = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    OfficialStampId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    VisualSignaturePath = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    VisualSignatureSha256 = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    CertificateSerial = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    CertificateStatus = table.Column<byte>(type: "tinyint", nullable: false),
                    IssuedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: true),
                    ExpiresAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: true),
                    RevokedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: true),
                    RevocationReasonAr = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    PublicKeyPem = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    EncryptedPrivateKeyBlob = table.Column<byte[]>(type: "varbinary(max)", nullable: false),
                    SigningPinHash = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    SigningPinSalt = table.Column<byte[]>(type: "varbinary(64)", maxLength: 64, nullable: false),
                    MustChangeSigningPin = table.Column<bool>(type: "bit", nullable: false),
                    FailedPinAttempts = table.Column<int>(type: "int", nullable: false),
                    PinLockoutEndUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: true),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserSignatureProfiles", x => x.Id);
                    table.ForeignKey(
                        name: "FK_UserSignatureProfiles_OfficialStamps_OfficialStampId",
                        column: x => x.OfficialStampId,
                        principalSchema: "config",
                        principalTable: "OfficialStamps",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_UserSignatureProfiles_Users_UserId",
                        column: x => x.UserId,
                        principalSchema: "iam",
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AuthorityDelegations_DelegateUserId_IsCancelled_StartDateUtc_EndDateUtc",
                schema: "core",
                table: "AuthorityDelegations",
                columns: new[] { "DelegateUserId", "IsCancelled", "StartDateUtc", "EndDateUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_AuthorityDelegations_DelegatorUserId",
                schema: "core",
                table: "AuthorityDelegations",
                column: "DelegatorUserId");

            migrationBuilder.CreateIndex(
                name: "IX_AuthorityDelegations_DepartmentId",
                schema: "core",
                table: "AuthorityDelegations",
                column: "DepartmentId");

            migrationBuilder.CreateIndex(
                name: "IX_DigitalSignatures_AttachmentId",
                schema: "core",
                table: "DigitalSignatures",
                column: "AttachmentId");

            migrationBuilder.CreateIndex(
                name: "IX_DigitalSignatures_CertificateSerialSnapshot",
                schema: "core",
                table: "DigitalSignatures",
                column: "CertificateSerialSnapshot");

            migrationBuilder.CreateIndex(
                name: "IX_DigitalSignatures_CorrespondenceId",
                schema: "core",
                table: "DigitalSignatures",
                column: "CorrespondenceId");

            migrationBuilder.CreateIndex(
                name: "IX_DigitalSignatures_DocumentSha256",
                schema: "core",
                table: "DigitalSignatures",
                column: "DocumentSha256");

            migrationBuilder.CreateIndex(
                name: "IX_OfficialStamps_Code",
                schema: "config",
                table: "OfficialStamps",
                column: "Code",
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_OfficialStamps_DepartmentId_IsActive",
                schema: "config",
                table: "OfficialStamps",
                columns: new[] { "DepartmentId", "IsActive" });

            migrationBuilder.CreateIndex(
                name: "IX_UserSignatureProfiles_CertificateSerial",
                schema: "iam",
                table: "UserSignatureProfiles",
                column: "CertificateSerial",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_UserSignatureProfiles_OfficialStampId",
                schema: "iam",
                table: "UserSignatureProfiles",
                column: "OfficialStampId");

            migrationBuilder.CreateIndex(
                name: "IX_UserSignatureProfiles_UserId",
                schema: "iam",
                table: "UserSignatureProfiles",
                column: "UserId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AuthorityDelegations",
                schema: "core");

            migrationBuilder.DropTable(
                name: "DigitalSignatures",
                schema: "core");

            migrationBuilder.DropTable(
                name: "UserSignatureProfiles",
                schema: "iam");

            migrationBuilder.DropTable(
                name: "OfficialStamps",
                schema: "config");

            migrationBuilder.DropColumn(
                name: "IsSignedImmutable",
                schema: "dms",
                table: "Attachments");
        }
    }
}
