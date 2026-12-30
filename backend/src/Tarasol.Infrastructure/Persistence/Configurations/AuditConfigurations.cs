using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tarasol.Domain.Entities.Audit;

namespace Tarasol.Infrastructure.Persistence.Configurations;

public sealed class AuditLogConfiguration : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> builder)
    {
        builder.ToTable("AuditLogs", "audit");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property(x => x.Username).HasMaxLength(80);
        builder.Property(x => x.IpAddress).HasMaxLength(64);
        builder.Property(x => x.ActionType).HasMaxLength(40).IsRequired();
        builder.Property(x => x.EntityName).HasMaxLength(100).IsRequired();
        builder.Property(x => x.EntityId).HasMaxLength(100);
        builder.Property(x => x.CorrelationId).HasMaxLength(64);
        builder.Property(x => x.SummaryAr).HasMaxLength(500);

        builder.HasIndex(x => x.OccurredAtUtc).IsDescending();
        builder.HasIndex(x => new { x.EntityName, x.EntityId });
        builder.HasIndex(x => x.UserId);
    }
}

public sealed class LoginLogConfiguration : IEntityTypeConfiguration<LoginLog>
{
    public void Configure(EntityTypeBuilder<LoginLog> builder)
    {
        builder.ToTable("LoginLogs", "audit");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property(x => x.UsernameAttempted).HasMaxLength(80).IsRequired();
        builder.Property(x => x.ClientApp).HasMaxLength(30).IsRequired();
        builder.Property(x => x.IpAddress).HasMaxLength(64).IsRequired();
        builder.Property(x => x.DeviceName).HasMaxLength(150);
        builder.Property(x => x.FailureReason).HasMaxLength(200);

        builder.HasIndex(x => x.OccurredAtUtc).IsDescending();
        builder.HasIndex(x => new { x.UsernameAttempted, x.Succeeded, x.OccurredAtUtc });
    }
}

public sealed class AttachmentAccessLogConfiguration : IEntityTypeConfiguration<AttachmentAccessLog>
{
    public void Configure(EntityTypeBuilder<AttachmentAccessLog> builder)
    {
        builder.ToTable("AttachmentAccessLogs", "audit");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property(x => x.Username).HasMaxLength(80).IsRequired();
        builder.Property(x => x.ForensicTraceCode).HasMaxLength(16).IsRequired();
        builder.Property(x => x.ActionType).HasMaxLength(40).IsRequired();
        builder.Property(x => x.TraceEventCode).HasMaxLength(40).IsRequired();
        builder.Property(x => x.DeliveredSha256).HasMaxLength(64).IsRequired();
        builder.Property(x => x.OriginalSha256).HasMaxLength(64).IsRequired();
        builder.Property(x => x.MachineName).HasMaxLength(150);
        builder.Property(x => x.IpAddress).HasMaxLength(64);

        builder.HasIndex(x => x.OccurredAtUtc).IsDescending();
        builder.HasIndex(x => x.ForensicTraceCode);
        builder.HasIndex(x => x.TraceEventCode).IsUnique();
        builder.HasIndex(x => x.DeliveredSha256);
        builder.HasIndex(x => x.AttachmentId);
        builder.HasIndex(x => x.UserId);
    }
}
