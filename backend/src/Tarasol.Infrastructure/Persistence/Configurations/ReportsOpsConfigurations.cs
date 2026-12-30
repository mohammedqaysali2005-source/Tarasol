using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tarasol.Domain.Entities.Ops;
using Tarasol.Domain.Entities.Reports;

namespace Tarasol.Infrastructure.Persistence.Configurations;

public sealed class ReportDefinitionConfiguration : IEntityTypeConfiguration<ReportDefinition>
{
    public void Configure(EntityTypeBuilder<ReportDefinition> builder)
    {
        builder.ToTable("ReportDefinitions", "reports");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property(x => x.ReportCode).HasMaxLength(20).IsRequired();
        builder.Property(x => x.GroupNameAr).HasMaxLength(120).IsRequired();
        builder.Property(x => x.TitleAr).HasMaxLength(250).IsRequired();
        builder.Property(x => x.DescriptionAr).HasMaxLength(500).IsRequired();
        builder.Property(x => x.RequiredPermissionCode).HasMaxLength(80).IsRequired();
        builder.Property(x => x.PageOrientation).HasMaxLength(20).HasDefaultValue("Auto").IsRequired();
        builder.Property(x => x.UseAuthorityLetterhead).HasDefaultValue(true);
        builder.Property(x => x.CustomSubtitleAr).HasMaxLength(400);
        builder.Property(x => x.AllowedRoleCodesJson).HasMaxLength(1000);
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasIndex(x => x.ReportCode).IsUnique().HasFilter("[IsDeleted] = 0");
        builder.HasIndex(x => x.DisplayOrder);
        builder.HasQueryFilter(x => !x.IsDeleted);
    }
}

public sealed class DocumentPrintLogConfiguration : IEntityTypeConfiguration<DocumentPrintLog>
{
    public void Configure(EntityTypeBuilder<DocumentPrintLog> builder)
    {
        builder.ToTable("DocumentPrintLogs", "reports");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property(x => x.Username).HasMaxLength(80).IsRequired();
        builder.Property(x => x.ReportCode).HasMaxLength(20).IsRequired();
        builder.Property(x => x.OutputFormat).HasMaxLength(20).IsRequired();
        builder.Property(x => x.WatermarkText).HasMaxLength(300).IsRequired();
        builder.Property(x => x.SignatureHmac).HasMaxLength(128).IsRequired();
        builder.Property(x => x.MachineName).HasMaxLength(120).IsRequired();

        builder.HasIndex(x => x.PrintedAtUtc).IsDescending();
        builder.HasIndex(x => new { x.CorrespondenceId, x.PrintedAtUtc });
    }
}

public sealed class NotificationItemConfiguration : IEntityTypeConfiguration<NotificationItem>
{
    public void Configure(EntityTypeBuilder<NotificationItem> builder)
    {
        builder.ToTable("NotificationItems", "ops");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property(x => x.Category).HasMaxLength(40).IsRequired();
        builder.Property(x => x.TitleAr).HasMaxLength(200).IsRequired();
        builder.Property(x => x.MessageAr).HasMaxLength(1000).IsRequired();
        builder.Property(x => x.Severity).HasMaxLength(20).IsRequired();

        builder.HasIndex(x => new { x.RecipientUserId, x.IsRead, x.CreatedAtUtc });
    }
}

public sealed class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        builder.ToTable("OutboxMessages", "ops");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property(x => x.EventType).HasMaxLength(120).IsRequired();
        builder.Property(x => x.PayloadJson).IsRequired();
        builder.Property(x => x.LastError).HasMaxLength(2000);

        builder.HasIndex(x => x.ProcessedAtUtc).HasFilter("[ProcessedAtUtc] IS NULL");
    }
}

public sealed class BackupJobLogConfiguration : IEntityTypeConfiguration<BackupJobLog>
{
    public void Configure(EntityTypeBuilder<BackupJobLog> builder)
    {
        builder.ToTable("BackupJobLogs", "ops");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property(x => x.BackupType).HasMaxLength(40).IsRequired();
        builder.Property(x => x.DestinationPath).HasMaxLength(500).IsRequired();
        builder.Property(x => x.Sha256Hash).HasMaxLength(64);
        builder.Property(x => x.Status).HasMaxLength(30).IsRequired();
        builder.Property(x => x.ErrorMessage).HasMaxLength(2000);

        builder.HasIndex(x => x.StartedAtUtc).IsDescending();
    }
}

public sealed class ScheduledJobRunConfiguration : IEntityTypeConfiguration<ScheduledJobRun>
{
    public void Configure(EntityTypeBuilder<ScheduledJobRun> builder)
    {
        builder.ToTable("ScheduledJobRuns", "ops");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property(x => x.JobName).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Status).HasMaxLength(30).IsRequired();
        builder.Property(x => x.SummaryMessage).HasMaxLength(500);

        builder.HasIndex(x => new { x.JobName, x.StartedAtUtc });
    }
}
