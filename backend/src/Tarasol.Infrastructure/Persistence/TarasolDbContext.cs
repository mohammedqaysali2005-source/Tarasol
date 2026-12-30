using Microsoft.EntityFrameworkCore;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Domain.Entities.Audit;
using Tarasol.Domain.Entities.Config;
using Tarasol.Domain.Entities.Core;
using Tarasol.Domain.Entities.Dms;
using Tarasol.Domain.Entities.Iam;
using Tarasol.Domain.Entities.Ops;
using Tarasol.Domain.Entities.Reports;

namespace Tarasol.Infrastructure.Persistence;

public sealed class TarasolDbContext : DbContext, IApplicationDbContext
{
    public TarasolDbContext(DbContextOptions<TarasolDbContext> options) : base(options)
    {
    }

    // IAM
    public DbSet<Department> Departments => Set<Department>();
    public DbSet<Section> Sections => Set<Section>();
    public DbSet<Employee> Employees => Set<Employee>();
    public DbSet<RoleTemplate> RoleTemplates => Set<RoleTemplate>();
    public DbSet<Permission> Permissions => Set<Permission>();
    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();
    public DbSet<User> Users => Set<User>();
    public DbSet<PasswordHistory> PasswordHistories => Set<PasswordHistory>();
    public DbSet<UserPermissionOverride> UserPermissionOverrides => Set<UserPermissionOverride>();
    public DbSet<UserSession> UserSessions => Set<UserSession>();
    public DbSet<UserYearAccess> UserYearAccess => Set<UserYearAccess>();
    public DbSet<GovernanceChangeRequest> GovernanceChangeRequests => Set<GovernanceChangeRequest>();
    public DbSet<UserSignatureProfile> UserSignatureProfiles => Set<UserSignatureProfile>();

    // AUDIT (Append-Only)
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<LoginLog> LoginLogs => Set<LoginLog>();
    public DbSet<AttachmentAccessLog> AttachmentAccessLogs => Set<AttachmentAccessLog>();

    // CORE
    public DbSet<FiscalHijriYear> FiscalHijriYears => Set<FiscalHijriYear>();
    public DbSet<ExternalEntity> ExternalEntities => Set<ExternalEntity>();
    public DbSet<Correspondence> Correspondences => Set<Correspondence>();
    public DbSet<CorrespondenceRouting> CorrespondenceRoutings => Set<CorrespondenceRouting>();
    public DbSet<CorrespondenceNote> CorrespondenceNotes => Set<CorrespondenceNote>();
    public DbSet<CorrespondenceLink> CorrespondenceLinks => Set<CorrespondenceLink>();
    public DbSet<CorrespondenceReadReceipt> CorrespondenceReadReceipts => Set<CorrespondenceReadReceipt>();
    public DbSet<CorrespondenceHistoryEntry> CorrespondenceHistoryEntries => Set<CorrespondenceHistoryEntry>();
    public DbSet<DigitalSignature> DigitalSignatures => Set<DigitalSignature>();
    public DbSet<AuthorityDelegation> AuthorityDelegations => Set<AuthorityDelegation>();
    public DbSet<CorrespondenceRecipient> CorrespondenceRecipients => Set<CorrespondenceRecipient>();

    // DMS
    public DbSet<ArchiveBox> ArchiveBoxes => Set<ArchiveBox>();
    public DbSet<CorrespondenceArchiveRecord> CorrespondenceArchiveRecords => Set<CorrespondenceArchiveRecord>();
    public DbSet<ArchiveFolder> ArchiveFolders => Set<ArchiveFolder>();
    public DbSet<FolderPermission> FolderPermissions => Set<FolderPermission>();
    public DbSet<StagingBatch> StagingBatches => Set<StagingBatch>();
    public DbSet<StagingBatchPage> StagingBatchPages => Set<StagingBatchPage>();
    public DbSet<Attachment> Attachments => Set<Attachment>();

    // CONFIG
    public DbSet<SystemSetting> SystemSettings => Set<SystemSetting>();
    public DbSet<HijriAdjustmentRule> HijriAdjustmentRules => Set<HijriAdjustmentRule>();
    public DbSet<OfficialHoliday> OfficialHolidays => Set<OfficialHoliday>();
    public DbSet<SlaPolicy> SlaPolicies => Set<SlaPolicy>();
    public DbSet<ReferenceLookupItem> ReferenceLookupItems => Set<ReferenceLookupItem>();
    public DbSet<BarcodeLabelTemplate> BarcodeLabelTemplates => Set<BarcodeLabelTemplate>();
    public DbSet<LetterTemplate> LetterTemplates => Set<LetterTemplate>();
    public DbSet<AuthorityBranding> AuthorityBrandings => Set<AuthorityBranding>();
    public DbSet<OfficialStamp> OfficialStamps => Set<OfficialStamp>();
    public DbSet<RoutingRule> RoutingRules => Set<RoutingRule>();
    public DbSet<TrackingRule> TrackingRules => Set<TrackingRule>();

    // REPORTS
    public DbSet<ReportDefinition> ReportDefinitions => Set<ReportDefinition>();
    public DbSet<DocumentPrintLog> DocumentPrintLogs => Set<DocumentPrintLog>();

    // OPS
    public DbSet<NotificationItem> NotificationItems => Set<NotificationItem>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();
    public DbSet<BackupJobLog> BackupJobLogs => Set<BackupJobLog>();
    public DbSet<ScheduledJobRun> ScheduledJobRuns => Set<ScheduledJobRun>();

    public IQueryable<TEntity> Query<TEntity>() where TEntity : class => Set<TEntity>().AsNoTracking();
    public IQueryable<TEntity> Track<TEntity>() where TEntity : class => Set<TEntity>();
    public new void Add<TEntity>(TEntity entity) where TEntity : class => Set<TEntity>().Add(entity);
    public void AddRange<TEntity>(IEnumerable<TEntity> entities) where TEntity : class => Set<TEntity>().AddRange(entities);
    public new void Remove<TEntity>(TEntity entity) where TEntity : class => Set<TEntity>().Remove(entity);

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<DateTime>().HaveColumnType("datetime2(7)");
        configurationBuilder.Properties<DateTime?>().HaveColumnType("datetime2(7)");
        base.ConfigureConventions(configurationBuilder);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.UseCollation("Arabic_100_CI_AS");
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(TarasolDbContext).Assembly);
        base.OnModelCreating(modelBuilder);
    }
}
