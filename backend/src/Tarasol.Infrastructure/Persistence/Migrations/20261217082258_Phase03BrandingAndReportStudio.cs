using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tarasol.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Phase03BrandingAndReportStudio : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AllowedRoleCodesJson",
                schema: "reports",
                table: "ReportDefinitions",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ColumnsConfigJson",
                schema: "reports",
                table: "ReportDefinitions",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CustomSubtitleAr",
                schema: "reports",
                table: "ReportDefinitions",
                type: "nvarchar(400)",
                maxLength: 400,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PageOrientation",
                schema: "reports",
                table: "ReportDefinitions",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Auto");

            migrationBuilder.AddColumn<string>(
                name: "SignOffBlocksJson",
                schema: "reports",
                table: "ReportDefinitions",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "UseAuthorityLetterhead",
                schema: "reports",
                table: "ReportDefinitions",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "DefaultFooterText",
                schema: "config",
                table: "LetterTemplates",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DefaultHeaderLinesJson",
                schema: "config",
                table: "LetterTemplates",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "RequiresOfficialSeal",
                schema: "config",
                table: "LetterTemplates",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "ShowBarcodeByDefault",
                schema: "config",
                table: "LetterTemplates",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "AuthorityBranding",
                schema: "config",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    Code = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    CountryHeaderLine1 = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    AuthorityNameAr = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    AuthorityShortNameAr = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    SubUnitHeaderAr = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    LeftHeaderTemplateAr = table.Column<string>(type: "nvarchar(600)", maxLength: 600, nullable: false),
                    FooterAddressLineAr = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    FooterContactLineAr = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    WatermarkPatternTemplate = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    PrimaryColorHex = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    DeepColorHex = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    AccentGoldHex = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    ShowEmblemInLetterhead = table.Column<bool>(type: "bit", nullable: false),
                    ShowDividerLine = table.Column<bool>(type: "bit", nullable: false),
                    LogoStoragePath = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    LogoMimeType = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: true),
                    LogoETag = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AuthorityBranding", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AuthorityBranding_Code",
                schema: "config",
                table: "AuthorityBranding",
                column: "Code",
                unique: true,
                filter: "[IsDeleted] = 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AuthorityBranding",
                schema: "config");

            migrationBuilder.DropColumn(
                name: "AllowedRoleCodesJson",
                schema: "reports",
                table: "ReportDefinitions");

            migrationBuilder.DropColumn(
                name: "ColumnsConfigJson",
                schema: "reports",
                table: "ReportDefinitions");

            migrationBuilder.DropColumn(
                name: "CustomSubtitleAr",
                schema: "reports",
                table: "ReportDefinitions");

            migrationBuilder.DropColumn(
                name: "PageOrientation",
                schema: "reports",
                table: "ReportDefinitions");

            migrationBuilder.DropColumn(
                name: "SignOffBlocksJson",
                schema: "reports",
                table: "ReportDefinitions");

            migrationBuilder.DropColumn(
                name: "UseAuthorityLetterhead",
                schema: "reports",
                table: "ReportDefinitions");

            migrationBuilder.DropColumn(
                name: "DefaultFooterText",
                schema: "config",
                table: "LetterTemplates");

            migrationBuilder.DropColumn(
                name: "DefaultHeaderLinesJson",
                schema: "config",
                table: "LetterTemplates");

            migrationBuilder.DropColumn(
                name: "RequiresOfficialSeal",
                schema: "config",
                table: "LetterTemplates");

            migrationBuilder.DropColumn(
                name: "ShowBarcodeByDefault",
                schema: "config",
                table: "LetterTemplates");
        }
    }
}
