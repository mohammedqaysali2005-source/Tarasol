using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tarasol.Domain.Entities.Config;

namespace Tarasol.Infrastructure.Persistence.Configurations;

public sealed class SystemSettingConfiguration : IEntityTypeConfiguration<SystemSetting>
{
    public void Configure(EntityTypeBuilder<SystemSetting> builder)
    {
        builder.ToTable("SystemSettings", "config");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property(x => x.Key).HasMaxLength(120).IsRequired();
        builder.Property(x => x.Category).HasMaxLength(60).IsRequired();
        builder.Property(x => x.Value).HasMaxLength(2000).IsRequired();
        builder.Property(x => x.DataType).HasMaxLength(30).IsRequired();
        builder.Property(x => x.DescriptionAr).HasMaxLength(400).IsRequired();
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasIndex(x => x.Key).IsUnique().HasFilter("[IsDeleted] = 0");
        builder.HasIndex(x => x.Category);
        builder.HasQueryFilter(x => !x.IsDeleted);
    }
}

public sealed class HijriAdjustmentRuleConfiguration : IEntityTypeConfiguration<HijriAdjustmentRule>
{
    public void Configure(EntityTypeBuilder<HijriAdjustmentRule> builder)
    {
        builder.ToTable("HijriAdjustmentRules", "config", t =>
        {
            t.HasCheckConstraint("CK_HijriAdjustmentRules_MonthRange", "[HijriMonth] BETWEEN 1 AND 12");
            t.HasCheckConstraint("CK_HijriAdjustmentRules_OffsetRange", "[OffsetDays] BETWEEN -2 AND 2");
        });
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property(x => x.ReasonAr).HasMaxLength(400).IsRequired();
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasIndex(x => new { x.HijriYear, x.HijriMonth }).IsUnique().HasFilter("[IsDeleted] = 0");
        builder.HasQueryFilter(x => !x.IsDeleted);
    }
}

public sealed class OfficialHolidayConfiguration : IEntityTypeConfiguration<OfficialHoliday>
{
    public void Configure(EntityTypeBuilder<OfficialHoliday> builder)
    {
        builder.ToTable("OfficialHolidays", "config");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property(x => x.NameAr).HasMaxLength(200).IsRequired();
        builder.Property(x => x.HijriDateString).HasMaxLength(20).IsRequired();
        builder.Property(x => x.Notes).HasMaxLength(400);
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasIndex(x => x.HolidayDateGregorian).HasFilter("[IsDeleted] = 0");
        builder.HasQueryFilter(x => !x.IsDeleted);
    }
}

public sealed class SlaPolicyConfiguration : IEntityTypeConfiguration<SlaPolicy>
{
    public void Configure(EntityTypeBuilder<SlaPolicy> builder)
    {
        builder.ToTable("SlaPolicies", "config");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasIndex(x => new { x.Priority, x.Direction }).IsUnique().HasFilter("[IsDeleted] = 0");
        builder.HasQueryFilter(x => !x.IsDeleted);
    }
}

public sealed class ReferenceLookupItemConfiguration : IEntityTypeConfiguration<ReferenceLookupItem>
{
    public void Configure(EntityTypeBuilder<ReferenceLookupItem> builder)
    {
        builder.ToTable("ReferenceLookupItems", "config");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property(x => x.Category).HasMaxLength(60).IsRequired();
        builder.Property(x => x.Code).HasMaxLength(40).IsRequired();
        builder.Property(x => x.NameAr).HasMaxLength(200).IsRequired();
        builder.Property(x => x.NameNormalized).HasMaxLength(200).IsRequired();
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasIndex(x => new { x.Category, x.Code }).IsUnique().HasFilter("[IsDeleted] = 0");
        builder.HasIndex(x => x.NameNormalized);
        builder.HasQueryFilter(x => !x.IsDeleted);
    }
}

public sealed class BarcodeLabelTemplateConfiguration : IEntityTypeConfiguration<BarcodeLabelTemplate>
{
    public void Configure(EntityTypeBuilder<BarcodeLabelTemplate> builder)
    {
        builder.ToTable("BarcodeLabelTemplates", "config");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property(x => x.Code).HasMaxLength(40).IsRequired();
        builder.Property(x => x.NameAr).HasMaxLength(150).IsRequired();
        builder.Property(x => x.ZplTemplate).IsRequired();
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasIndex(x => x.Code).IsUnique().HasFilter("[IsDeleted] = 0");
        builder.HasQueryFilter(x => !x.IsDeleted);
    }
}

public sealed class LetterTemplateConfiguration : IEntityTypeConfiguration<LetterTemplate>
{
    public void Configure(EntityTypeBuilder<LetterTemplate> builder)
    {
        builder.ToTable("LetterTemplates", "config");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property(x => x.Code).HasMaxLength(40).IsRequired();
        builder.Property(x => x.NameAr).HasMaxLength(200).IsRequired();
        builder.Property(x => x.CategoryAr).HasMaxLength(80).IsRequired();
        builder.Property(x => x.BodyTemplate).IsRequired();
        builder.Property(x => x.FooterText).HasMaxLength(500);
        builder.Property(x => x.DefaultHeaderLinesJson).HasMaxLength(2000);
        builder.Property(x => x.DefaultFooterText).HasMaxLength(500);
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasIndex(x => x.Code).IsUnique().HasFilter("[IsDeleted] = 0");
        builder.HasQueryFilter(x => !x.IsDeleted);
    }
}

public sealed class AuthorityBrandingConfiguration : IEntityTypeConfiguration<AuthorityBranding>
{
    public void Configure(EntityTypeBuilder<AuthorityBranding> builder)
    {
        builder.ToTable("AuthorityBranding", "config");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property(x => x.Code).HasMaxLength(40).IsRequired();
        builder.Property(x => x.CountryHeaderLine1).HasMaxLength(120).IsRequired();
        builder.Property(x => x.MinistryHeaderLineAr).HasMaxLength(150).HasDefaultValue("الجهة الخارجية (أ)").IsRequired();
        builder.Property(x => x.AuthorityNameAr).HasMaxLength(200).IsRequired();
        builder.Property(x => x.AuthorityShortNameAr).HasMaxLength(120).IsRequired();
        builder.Property(x => x.SubUnitHeaderAr).HasMaxLength(200).IsRequired();
        builder.Property(x => x.CountryHeaderEn).HasMaxLength(150).HasDefaultValue("Electronic Administration System").IsRequired();
        builder.Property(x => x.MinistryHeaderEn).HasMaxLength(150).HasDefaultValue("").IsRequired();
        builder.Property(x => x.AuthorityNameEn).HasMaxLength(250).HasDefaultValue("Tarasol Correspondence Management System").IsRequired();
        builder.Property(x => x.LeftHeaderTemplateAr).HasMaxLength(600).IsRequired();
        builder.Property(x => x.FooterAddressLineAr).HasMaxLength(300).IsRequired();
        builder.Property(x => x.FooterContactLineAr).HasMaxLength(300).IsRequired();
        builder.Property(x => x.WatermarkPatternTemplate).HasMaxLength(300).IsRequired();
        builder.Property(x => x.PrimaryColorHex).HasMaxLength(10).IsRequired();
        builder.Property(x => x.DeepColorHex).HasMaxLength(10).IsRequired();
        builder.Property(x => x.AccentGoldHex).HasMaxLength(10).IsRequired();
        builder.Property(x => x.LogoHeightMm).HasDefaultValue(29);
        builder.Property(x => x.WatermarkLogoOpacity).HasDefaultValue(0.05d);
        builder.Property(x => x.ShowWatermarkLogo).HasDefaultValue(true);
        builder.Property(x => x.LogoStoragePath).HasMaxLength(500);
        builder.Property(x => x.LogoMimeType).HasMaxLength(60);
        builder.Property(x => x.LogoETag).HasMaxLength(100);
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasIndex(x => x.Code).IsUnique().HasFilter("[IsDeleted] = 0");
        builder.HasQueryFilter(x => !x.IsDeleted);
    }
}

public sealed class OfficialStampConfiguration : IEntityTypeConfiguration<OfficialStamp>
{
    public void Configure(EntityTypeBuilder<OfficialStamp> builder)
    {
        builder.ToTable("OfficialStamps", "config");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property(x => x.Code).HasMaxLength(40).IsRequired();
        builder.Property(x => x.NameAr).HasMaxLength(200).IsRequired();
        builder.Property(x => x.ImageStoragePath).HasMaxLength(500).IsRequired();
        builder.Property(x => x.Sha256Hash).HasMaxLength(64).IsRequired();
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasIndex(x => x.Code).IsUnique().HasFilter("[IsDeleted] = 0");
        builder.HasIndex(x => new { x.DepartmentId, x.IsActive });
        builder.HasQueryFilter(x => !x.IsDeleted);
    }
}

public sealed class RoutingRuleConfiguration : IEntityTypeConfiguration<RoutingRule>
{
    public void Configure(EntityTypeBuilder<RoutingRule> builder)
    {
        builder.ToTable("RoutingRules", "config");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property(x => x.FromRoleCode).HasMaxLength(60);
        builder.Property(x => x.ToRoleCode).HasMaxLength(60);
        builder.Property(x => x.NotesAr).HasMaxLength(400);
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasIndex(x => new { x.IsActive, x.IsAllowed, x.FromDepartmentId, x.ToDepartmentId });
        builder.HasQueryFilter(x => !x.IsDeleted);
    }
}

public sealed class TrackingRuleConfiguration : IEntityTypeConfiguration<TrackingRule>
{
    public void Configure(EntityTypeBuilder<TrackingRule> builder)
    {
        builder.ToTable("TrackingRules", "config");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property(x => x.RoleCode).HasMaxLength(60);
        builder.Property(x => x.NotesAr).HasMaxLength(400);
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasIndex(x => new { x.IsActive, x.DepartmentId, x.RoleCode, x.UserId });
        builder.HasQueryFilter(x => !x.IsDeleted);
    }
}
