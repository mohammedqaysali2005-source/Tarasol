using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tarasol.Domain.Entities.Dms;

namespace Tarasol.Infrastructure.Persistence.Configurations;

public sealed class ArchiveBoxConfiguration : IEntityTypeConfiguration<ArchiveBox>
{
    public void Configure(EntityTypeBuilder<ArchiveBox> builder)
    {
        builder.ToTable("ArchiveBoxes", "dms");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property(x => x.BoxNumber).HasMaxLength(40).IsRequired();
        builder.Property(x => x.TitleAr).HasMaxLength(200).IsRequired();
        builder.Property(x => x.ShelfLocation).HasMaxLength(200).IsRequired();
        builder.Property(x => x.AisleCode).HasMaxLength(40);
        builder.Property(x => x.RackCode).HasMaxLength(40);
        builder.Property(x => x.StatusAr).HasMaxLength(40).IsRequired();
        builder.Property(x => x.Notes).HasMaxLength(500);
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasIndex(x => x.BoxNumber).IsUnique().HasFilter("[IsDeleted] = 0");
        builder.HasIndex(x => new { x.HijriYear, x.DisposalScheduledYearHijri });
        builder.HasQueryFilter(x => !x.IsDeleted);
    }
}

public sealed class CorrespondenceArchiveRecordConfiguration : IEntityTypeConfiguration<CorrespondenceArchiveRecord>
{
    public void Configure(EntityTypeBuilder<CorrespondenceArchiveRecord> builder)
    {
        builder.ToTable("CorrespondenceArchiveRecords", "dms");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property(x => x.FileCode).HasMaxLength(50).IsRequired();
        builder.Property(x => x.ArchivedHijriDate).HasMaxLength(20).IsRequired();
        builder.Property(x => x.DisposalMinutesNumber).HasMaxLength(60);
        builder.Property(x => x.Notes).HasMaxLength(500);
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasIndex(x => x.CorrespondenceId).IsUnique().HasFilter("[IsDeleted] = 0");
        builder.HasIndex(x => new { x.ArchiveBoxId, x.FileCode });
        builder.HasIndex(x => new { x.RetentionExpiryHijriYear, x.IsDisposed });

        builder.HasOne(x => x.Correspondence)
            .WithOne(x => x.ArchiveRecord)
            .HasForeignKey<CorrespondenceArchiveRecord>(x => x.CorrespondenceId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.ArchiveBox)
            .WithMany(x => x.Records)
            .HasForeignKey(x => x.ArchiveBoxId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.ArchiveFolder)
            .WithMany()
            .HasForeignKey(x => x.ArchiveFolderId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasQueryFilter(x => !x.IsDeleted);
    }
}

public sealed class StagingBatchConfiguration : IEntityTypeConfiguration<StagingBatch>
{
    public void Configure(EntityTypeBuilder<StagingBatch> builder)
    {
        builder.ToTable("StagingBatches", "dms");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property(x => x.BatchCode).HasMaxLength(40).IsRequired();
        builder.Property(x => x.ScannerDeviceName).HasMaxLength(150);
        builder.Property(x => x.StatusAr).HasMaxLength(40).IsRequired();
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasIndex(x => x.BatchCode).IsUnique().HasFilter("[IsDeleted] = 0");
        builder.HasIndex(x => new { x.OwnerUserId, x.StatusAr });
        builder.HasIndex(x => new { x.StatusAr, x.ExpiresAtUtc });
        builder.HasQueryFilter(x => !x.IsDeleted);
    }
}

public sealed class StagingBatchPageConfiguration : IEntityTypeConfiguration<StagingBatchPage>
{
    public void Configure(EntityTypeBuilder<StagingBatchPage> builder)
    {
        builder.ToTable("StagingBatchPages", "dms");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property(x => x.StorageRelativePath).HasMaxLength(500).IsRequired();
        builder.Property(x => x.FileName).HasMaxLength(260).IsRequired();
        builder.Property(x => x.MimeType).HasMaxLength(120).IsRequired();
        builder.Property(x => x.Sha256Hash).HasMaxLength(64).IsRequired();

        builder.HasIndex(x => new { x.StagingBatchId, x.PageOrder });

        builder.HasOne(x => x.StagingBatch)
            .WithMany(x => x.Pages)
            .HasForeignKey(x => x.StagingBatchId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasQueryFilter(x => !x.StagingBatch.IsDeleted);
    }
}

public sealed class AttachmentConfiguration : IEntityTypeConfiguration<Attachment>
{
    public void Configure(EntityTypeBuilder<Attachment> builder)
    {
        builder.ToTable("Attachments", "dms");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property(x => x.OriginalFileName).HasMaxLength(260).IsRequired();
        builder.Property(x => x.StoredRelativePath).HasMaxLength(500).IsRequired();
        builder.Property(x => x.MimeType).HasMaxLength(120).IsRequired();
        builder.Property(x => x.FileExtension).HasMaxLength(20).IsRequired();
        builder.Property(x => x.Sha256Hash).HasMaxLength(64).IsRequired();
        builder.Property(x => x.EncryptionKeyVersion).HasMaxLength(32).IsRequired();
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasIndex(x => x.CorrespondenceId);
        builder.HasIndex(x => x.Sha256Hash);

        builder.HasOne(x => x.Correspondence)
            .WithMany(x => x.Attachments)
            .HasForeignKey(x => x.CorrespondenceId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasQueryFilter(x => !x.IsDeleted);
    }
}

public sealed class ArchiveFolderConfiguration : IEntityTypeConfiguration<ArchiveFolder>
{
    public void Configure(EntityTypeBuilder<ArchiveFolder> builder)
    {
        builder.ToTable("ArchiveFolders", "dms");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property(x => x.Code).HasMaxLength(40).IsRequired();
        builder.Property(x => x.NameAr).HasMaxLength(200).IsRequired();
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasIndex(x => x.Code).IsUnique().HasFilter("[IsDeleted] = 0");
        builder.HasIndex(x => x.ParentFolderId);

        builder.HasOne(x => x.ParentFolder)
            .WithMany(x => x.SubFolders)
            .HasForeignKey(x => x.ParentFolderId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Department)
            .WithMany()
            .HasForeignKey(x => x.DepartmentId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasQueryFilter(x => !x.IsDeleted);
    }
}

public sealed class FolderPermissionConfiguration : IEntityTypeConfiguration<FolderPermission>
{
    public void Configure(EntityTypeBuilder<FolderPermission> builder)
    {
        builder.ToTable("FolderPermissions", "dms");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasIndex(x => new { x.FolderId, x.UserId, x.RoleTemplateId });

        builder.HasOne(x => x.Folder)
            .WithMany(x => x.Permissions)
            .HasForeignKey(x => x.FolderId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasQueryFilter(x => !x.IsDeleted);
    }
}
