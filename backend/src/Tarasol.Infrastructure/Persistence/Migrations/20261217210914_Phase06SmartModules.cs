using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tarasol.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Phase06SmartModules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsManagerNotification",
                schema: "core",
                table: "CorrespondenceNotes",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "RelatedRoutingId",
                schema: "core",
                table: "CorrespondenceNotes",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "TargetUserId",
                schema: "core",
                table: "CorrespondenceNotes",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ArchiveFolderId",
                schema: "dms",
                table: "CorrespondenceArchiveRecords",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IncludesRoutingReply",
                schema: "core",
                table: "AuthorityDelegations",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "ArchiveFolders",
                schema: "dms",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    ParentFolderId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Code = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    NameAr = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    DefaultRetentionYears = table.Column<int>(type: "int", nullable: false),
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
                    table.PrimaryKey("PK_ArchiveFolders", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ArchiveFolders_ArchiveFolders_ParentFolderId",
                        column: x => x.ParentFolderId,
                        principalSchema: "dms",
                        principalTable: "ArchiveFolders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ArchiveFolders_Departments_DepartmentId",
                        column: x => x.DepartmentId,
                        principalSchema: "iam",
                        principalTable: "Departments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CorrespondenceRecipients",
                schema: "core",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    CorrespondenceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ExternalEntityId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RecipientRole = table.Column<byte>(type: "tinyint", nullable: false),
                    IsDelivered = table.Column<bool>(type: "bit", nullable: false),
                    DeliveredAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: true),
                    DeliveryRecipientName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    DeliveryReceiptCode = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: true),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CorrespondenceRecipients", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CorrespondenceRecipients_Correspondences_CorrespondenceId",
                        column: x => x.CorrespondenceId,
                        principalSchema: "core",
                        principalTable: "Correspondences",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_CorrespondenceRecipients_ExternalEntities_ExternalEntityId",
                        column: x => x.ExternalEntityId,
                        principalSchema: "core",
                        principalTable: "ExternalEntities",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FolderPermissions",
                schema: "dms",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    FolderId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RoleTemplateId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CanRead = table.Column<bool>(type: "bit", nullable: false),
                    CanDeposit = table.Column<bool>(type: "bit", nullable: false),
                    CanExport = table.Column<bool>(type: "bit", nullable: false),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FolderPermissions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FolderPermissions_ArchiveFolders_FolderId",
                        column: x => x.FolderId,
                        principalSchema: "dms",
                        principalTable: "ArchiveFolders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CorrespondenceNotes_TargetUserId",
                schema: "core",
                table: "CorrespondenceNotes",
                column: "TargetUserId");

            migrationBuilder.CreateIndex(
                name: "IX_CorrespondenceArchiveRecords_ArchiveFolderId",
                schema: "dms",
                table: "CorrespondenceArchiveRecords",
                column: "ArchiveFolderId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_AuthorityDelegations_DifferentUsers",
                schema: "core",
                table: "AuthorityDelegations",
                sql: "[DelegatorUserId] <> [DelegateUserId]");

            migrationBuilder.CreateIndex(
                name: "IX_ArchiveFolders_Code",
                schema: "dms",
                table: "ArchiveFolders",
                column: "Code",
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_ArchiveFolders_DepartmentId",
                schema: "dms",
                table: "ArchiveFolders",
                column: "DepartmentId");

            migrationBuilder.CreateIndex(
                name: "IX_ArchiveFolders_ParentFolderId",
                schema: "dms",
                table: "ArchiveFolders",
                column: "ParentFolderId");

            migrationBuilder.CreateIndex(
                name: "IX_CorrespondenceRecipients_CorrespondenceId_ExternalEntityId",
                schema: "core",
                table: "CorrespondenceRecipients",
                columns: new[] { "CorrespondenceId", "ExternalEntityId" },
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_CorrespondenceRecipients_ExternalEntityId",
                schema: "core",
                table: "CorrespondenceRecipients",
                column: "ExternalEntityId");

            migrationBuilder.CreateIndex(
                name: "IX_FolderPermissions_FolderId_UserId_RoleTemplateId",
                schema: "dms",
                table: "FolderPermissions",
                columns: new[] { "FolderId", "UserId", "RoleTemplateId" });

            migrationBuilder.AddForeignKey(
                name: "FK_CorrespondenceArchiveRecords_ArchiveFolders_ArchiveFolderId",
                schema: "dms",
                table: "CorrespondenceArchiveRecords",
                column: "ArchiveFolderId",
                principalSchema: "dms",
                principalTable: "ArchiveFolders",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_CorrespondenceArchiveRecords_ArchiveFolders_ArchiveFolderId",
                schema: "dms",
                table: "CorrespondenceArchiveRecords");

            migrationBuilder.DropTable(
                name: "CorrespondenceRecipients",
                schema: "core");

            migrationBuilder.DropTable(
                name: "FolderPermissions",
                schema: "dms");

            migrationBuilder.DropTable(
                name: "ArchiveFolders",
                schema: "dms");

            migrationBuilder.DropIndex(
                name: "IX_CorrespondenceNotes_TargetUserId",
                schema: "core",
                table: "CorrespondenceNotes");

            migrationBuilder.DropIndex(
                name: "IX_CorrespondenceArchiveRecords_ArchiveFolderId",
                schema: "dms",
                table: "CorrespondenceArchiveRecords");

            migrationBuilder.DropCheckConstraint(
                name: "CK_AuthorityDelegations_DifferentUsers",
                schema: "core",
                table: "AuthorityDelegations");

            migrationBuilder.DropColumn(
                name: "IsManagerNotification",
                schema: "core",
                table: "CorrespondenceNotes");

            migrationBuilder.DropColumn(
                name: "RelatedRoutingId",
                schema: "core",
                table: "CorrespondenceNotes");

            migrationBuilder.DropColumn(
                name: "TargetUserId",
                schema: "core",
                table: "CorrespondenceNotes");

            migrationBuilder.DropColumn(
                name: "ArchiveFolderId",
                schema: "dms",
                table: "CorrespondenceArchiveRecords");

            migrationBuilder.DropColumn(
                name: "IncludesRoutingReply",
                schema: "core",
                table: "AuthorityDelegations");
        }
    }
}
