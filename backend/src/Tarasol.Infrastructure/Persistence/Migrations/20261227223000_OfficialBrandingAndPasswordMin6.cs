using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Tarasol.Infrastructure.Persistence;

#nullable disable

namespace Tarasol.Infrastructure.Persistence.Migrations
{
    [DbContext(typeof(TarasolDbContext))]
    [Migration("20261227223000_OfficialBrandingAndPasswordMin6")]
    public partial class OfficialBrandingAndPasswordMin6 : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "MinistryHeaderLineAr",
                schema: "config",
                table: "AuthorityBranding",
                type: "nvarchar(150)",
                maxLength: 150,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "CountryHeaderEn",
                schema: "config",
                table: "AuthorityBranding",
                type: "nvarchar(150)",
                maxLength: 150,
                nullable: false,
                defaultValue: "Electronic Administration System");

            migrationBuilder.AddColumn<string>(
                name: "MinistryHeaderEn",
                schema: "config",
                table: "AuthorityBranding",
                type: "nvarchar(150)",
                maxLength: 150,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "AuthorityNameEn",
                schema: "config",
                table: "AuthorityBranding",
                type: "nvarchar(250)",
                maxLength: 250,
                nullable: false,
                defaultValue: "Tarasol Correspondence Management System");

            migrationBuilder.AddColumn<int>(
                name: "LogoHeightMm",
                schema: "config",
                table: "AuthorityBranding",
                type: "int",
                nullable: false,
                defaultValue: 29);

            migrationBuilder.AddColumn<double>(
                name: "WatermarkLogoOpacity",
                schema: "config",
                table: "AuthorityBranding",
                type: "float",
                nullable: false,
                defaultValue: 0.05d);

            migrationBuilder.AddColumn<bool>(
                name: "ShowWatermarkLogo",
                schema: "config",
                table: "AuthorityBranding",
                type: "bit",
                nullable: false,
                defaultValue: true);

            // Normalize default AuthorityBranding values for generic deployment
            migrationBuilder.Sql("""
                UPDATE [config].[AuthorityBranding]
                SET
                    [CountryHeaderLine1] = CASE
                        WHEN LTRIM(RTRIM([CountryHeaderLine1])) = N'' THEN N'منظومة الإدارة الإلكترونية'
                        ELSE [CountryHeaderLine1]
                    END,
                    [LeftHeaderTemplateAr] = CASE
                        WHEN [LeftHeaderTemplateAr] LIKE N'الرقم: {{RegistryNumber}}%'
                            THEN N'الرقم المرجعي: {{RegistryNumber}}' + CHAR(10) + N'التاريخ الهجري: {{HijriDate}}' + CHAR(10) + N'الموافق: {{GregorianDate}}'
                        ELSE [LeftHeaderTemplateAr]
                    END,
                    [FooterAddressLineAr] = CASE
                        WHEN LTRIM(RTRIM([FooterAddressLineAr])) = N''
                            THEN N'وثيقة رسمية صادرة إلكترونياً عبر نظام «تراسل»'
                        ELSE [FooterAddressLineAr]
                    END,
                    [PrimaryColorHex] = CASE WHEN [PrimaryColorHex] = N'#114B43' THEN N'#0F4C4C' ELSE [PrimaryColorHex] END,
                    [AccentGoldHex] = CASE WHEN [AccentGoldHex] = N'#B59454' THEN N'#C9A65B' ELSE [AccentGoldHex] END,
                    [LogoHeightMm] = 29,
                    [WatermarkLogoOpacity] = 0.05,
                    [ShowWatermarkLogo] = 1
                WHERE [IsDeleted] = 0;

                -- Update minimum password length setting from 10 to 6
                UPDATE [config].[SystemSettings]
                SET [Value] = N'6'
                WHERE [Key] = N'Security.PasswordMinLength' AND [Value] IN (N'8', N'9', N'10');
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "MinistryHeaderLineAr", schema: "config", table: "AuthorityBranding");
            migrationBuilder.DropColumn(name: "CountryHeaderEn", schema: "config", table: "AuthorityBranding");
            migrationBuilder.DropColumn(name: "MinistryHeaderEn", schema: "config", table: "AuthorityBranding");
            migrationBuilder.DropColumn(name: "AuthorityNameEn", schema: "config", table: "AuthorityBranding");
            migrationBuilder.DropColumn(name: "LogoHeightMm", schema: "config", table: "AuthorityBranding");
            migrationBuilder.DropColumn(name: "WatermarkLogoOpacity", schema: "config", table: "AuthorityBranding");
            migrationBuilder.DropColumn(name: "ShowWatermarkLogo", schema: "config", table: "AuthorityBranding");
        }
    }
}
