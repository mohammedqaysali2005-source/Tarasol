using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tarasol.Domain.Entities.Core;

namespace Tarasol.Infrastructure.Persistence.Configurations;

public sealed class FiscalHijriYearConfiguration : IEntityTypeConfiguration<FiscalHijriYear>
{
    public void Configure(EntityTypeBuilder<FiscalHijriYear> builder)
    {
        builder.ToTable("FiscalHijriYears", "core");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property(x => x.NameAr).HasMaxLength(80).IsRequired();
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasIndex(x => x.HijriYear).IsUnique().HasFilter("[IsDeleted] = 0");
        builder.HasQueryFilter(x => !x.IsDeleted);
    }
}

public sealed class ExternalEntityConfiguration : IEntityTypeConfiguration<ExternalEntity>
{
    public void Configure(EntityTypeBuilder<ExternalEntity> builder)
    {
        builder.ToTable("ExternalEntities", "core");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property(x => x.Code).HasMaxLength(30).IsRequired();
        builder.Property(x => x.NameAr).HasMaxLength(250).IsRequired();
        builder.Property(x => x.NameNormalized).HasMaxLength(250).IsRequired();
        builder.Property(x => x.EntityTypeAr).HasMaxLength(60).IsRequired();
        builder.Property(x => x.GovernorateAr).HasMaxLength(80).IsRequired();
        builder.Property(x => x.Phone).HasMaxLength(50);
        builder.Property(x => x.Email).HasMaxLength(150);
        builder.Property(x => x.AddressAr).HasMaxLength(400);
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasIndex(x => x.Code).IsUnique().HasFilter("[IsDeleted] = 0");
        builder.HasIndex(x => x.NameNormalized);
        builder.HasIndex(x => new { x.EntityTypeAr, x.GovernorateAr, x.IsActive });

        builder.HasQueryFilter(x => !x.IsDeleted);
    }
}

public sealed class CorrespondenceConfiguration : IEntityTypeConfiguration<Correspondence>
{
    public void Configure(EntityTypeBuilder<Correspondence> builder)
    {
        builder.ToTable("Correspondences", "core");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property(x => x.RegistryNumber).HasMaxLength(40).IsRequired();
        builder.Property(x => x.ClassificationAr).HasMaxLength(60).IsRequired();
        builder.Property(x => x.SourceTypeAr).HasMaxLength(40).IsRequired();
        builder.Property(x => x.Subject).HasMaxLength(500).IsRequired();
        builder.Property(x => x.SubjectNormalized).HasMaxLength(500).IsRequired();
        builder.Property(x => x.SummaryAr).HasMaxLength(2000);
        builder.Property(x => x.SearchTags).HasMaxLength(1000);
        builder.Property(x => x.SearchTagsNormalized).HasMaxLength(1000);
        builder.Property(x => x.ExternalReferenceNumber).HasMaxLength(120);
        builder.Property(x => x.RegisteredHijriDate).HasMaxLength(20).IsRequired();
        builder.Property(x => x.DueDateHijri).HasMaxLength(20);
        builder.Property(x => x.DueDateLastChangeReason).HasMaxLength(500);
        builder.Property(x => x.LockReason).HasMaxLength(300);
        builder.Property(x => x.ReplyStatusAr).HasMaxLength(100);
        builder.Property(x => x.SettlementNote).HasMaxLength(500);
        builder.Property(x => x.SignedQrPayload).HasMaxLength(1000);
        builder.Property(x => x.WaitingMode).HasConversion<byte?>();
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasIndex(x => x.RegistryNumber).IsUnique().HasFilter("[IsDeleted] = 0");
        builder.HasIndex(x => new { x.CurrentHolderDepartmentId, x.CurrentHolderEmployeeId, x.Status })
            .HasFilter("[IsDeleted] = 0 AND [CurrentHolderDepartmentId] IS NOT NULL");
        builder.HasIndex(x => x.WaitingBatchGroupId)
            .HasFilter("[IsDeleted] = 0 AND [WaitingBatchGroupId] IS NOT NULL");
        builder.HasIndex(x => new { x.HijriYear, x.Direction, x.Status, x.OwnerDepartmentId })
            .IncludeProperties(x => new { x.RegistryNumber, x.Subject, x.Priority, x.SecrecyLevel, x.DueDateUtc, x.RegisteredAtUtc, x.OwnerSectionId, x.AssignedEmployeeId })
            .HasFilter("[IsDeleted] = 0");
        builder.HasIndex(x => new { x.DueDateUtc, x.Status })
            .HasFilter("[IsDeleted] = 0 AND [DueDateUtc] IS NOT NULL");
        builder.HasIndex(x => x.SubjectNormalized);
        builder.HasIndex(x => x.SearchTagsNormalized);

        builder.HasOne(x => x.ExternalEntity)
            .WithMany()
            .HasForeignKey(x => x.ExternalEntityId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.OwnerDepartment)
            .WithMany()
            .HasForeignKey(x => x.OwnerDepartmentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.OwnerSection)
            .WithMany()
            .HasForeignKey(x => x.OwnerSectionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.AssignedEmployee)
            .WithMany()
            .HasForeignKey(x => x.AssignedEmployeeId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.RelatedCorrespondence)
            .WithMany()
            .HasForeignKey(x => x.RelatedCorrespondenceId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasQueryFilter(x => !x.IsDeleted);
    }
}

public sealed class CorrespondenceRoutingConfiguration : IEntityTypeConfiguration<CorrespondenceRouting>
{
    public void Configure(EntityTypeBuilder<CorrespondenceRouting> builder)
    {
        builder.ToTable("CorrespondenceRoutings", "core");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property(x => x.InstructionText).HasMaxLength(1000).IsRequired();
        builder.Property(x => x.InstructionNormalized).HasMaxLength(1000).IsRequired();
        builder.Property(x => x.SentHijriDate).HasMaxLength(20).IsRequired();
        builder.Property(x => x.DeliveryManifestNumber).HasMaxLength(50);
        builder.Property(x => x.RoutingMode).HasConversion<byte>().HasDefaultValue(Tarasol.Domain.Enums.RoutingMode.ExclusiveTransfer);
        builder.Property(x => x.ReplyText).HasMaxLength(2000);
        builder.Property(x => x.ReturnReason).HasMaxLength(1000);
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasIndex(x => new { x.ToDepartmentId, x.Status, x.IsPrimary })
            .IncludeProperties(x => new { x.CorrespondenceId, x.SentAtUtc, x.StepDueDateUtc, x.ToSectionId, x.ToEmployeeId })
            .HasFilter("[IsDeleted] = 0");
        builder.HasIndex(x => new { x.CorrespondenceId, x.SequenceOrder });
        builder.HasIndex(x => x.BatchGroupId)
            .HasFilter("[IsDeleted] = 0 AND [BatchGroupId] IS NOT NULL");
        builder.HasIndex(x => x.ParentRoutingId)
            .HasFilter("[IsDeleted] = 0 AND [ParentRoutingId] IS NOT NULL");

        builder.HasOne(x => x.Correspondence)
            .WithMany(x => x.Routings)
            .HasForeignKey(x => x.CorrespondenceId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.ToDepartment)
            .WithMany()
            .HasForeignKey(x => x.ToDepartmentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.ToSection)
            .WithMany()
            .HasForeignKey(x => x.ToSectionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.ToEmployee)
            .WithMany()
            .HasForeignKey(x => x.ToEmployeeId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasQueryFilter(x => !x.IsDeleted);
    }
}

public sealed class CorrespondenceNoteConfiguration : IEntityTypeConfiguration<CorrespondenceNote>
{
    public void Configure(EntityTypeBuilder<CorrespondenceNote> builder)
    {
        builder.ToTable("CorrespondenceNotes", "core");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property(x => x.NoteText).HasMaxLength(4000).IsRequired();
        builder.Property(x => x.NoteNormalized).HasMaxLength(4000).IsRequired();
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasIndex(x => x.CorrespondenceId);
        builder.HasIndex(x => x.NoteNormalized);
        builder.HasIndex(x => x.TargetUserId);

        builder.HasOne(x => x.Correspondence)
            .WithMany(x => x.Notes)
            .HasForeignKey(x => x.CorrespondenceId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasQueryFilter(x => !x.IsDeleted);
    }
}

public sealed class CorrespondenceLinkConfiguration : IEntityTypeConfiguration<CorrespondenceLink>
{
    public void Configure(EntityTypeBuilder<CorrespondenceLink> builder)
    {
        builder.ToTable("CorrespondenceLinks", "core");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property(x => x.LinkTypeAr).HasMaxLength(60).IsRequired();
        builder.Property(x => x.Notes).HasMaxLength(500);
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasIndex(x => new { x.SourceCorrespondenceId, x.TargetCorrespondenceId })
            .IsUnique()
            .HasFilter("[IsDeleted] = 0");

        builder.HasOne(x => x.SourceCorrespondence)
            .WithMany()
            .HasForeignKey(x => x.SourceCorrespondenceId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.TargetCorrespondence)
            .WithMany()
            .HasForeignKey(x => x.TargetCorrespondenceId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasQueryFilter(x => !x.IsDeleted);
    }
}

public sealed class CorrespondenceReadReceiptConfiguration : IEntityTypeConfiguration<CorrespondenceReadReceipt>
{
    public void Configure(EntityTypeBuilder<CorrespondenceReadReceipt> builder)
    {
        builder.ToTable("CorrespondenceReadReceipts", "core");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasDefaultValueSql("NEWSEQUENTIALID()");

        builder.HasIndex(x => new { x.CorrespondenceId, x.UserId }).IsUnique();

        builder.HasOne(x => x.Correspondence)
            .WithMany(x => x.ReadReceipts)
            .HasForeignKey(x => x.CorrespondenceId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasQueryFilter(x => !x.Correspondence.IsDeleted);
    }
}

public sealed class CorrespondenceHistoryEntryConfiguration : IEntityTypeConfiguration<CorrespondenceHistoryEntry>
{
    public void Configure(EntityTypeBuilder<CorrespondenceHistoryEntry> builder)
    {
        builder.ToTable("CorrespondenceHistoryEntries", "core");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property(x => x.OccurredHijriDate).HasMaxLength(20).IsRequired();
        builder.Property(x => x.ActorNameAr).HasMaxLength(200).IsRequired();
        builder.Property(x => x.EventType).HasMaxLength(60).IsRequired();
        builder.Property(x => x.DescriptionAr).HasMaxLength(1000).IsRequired();

        builder.HasIndex(x => new { x.CorrespondenceId, x.OccurredAtUtc });

        builder.HasOne(x => x.Correspondence)
            .WithMany(x => x.HistoryEntries)
            .HasForeignKey(x => x.CorrespondenceId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasQueryFilter(x => !x.Correspondence.IsDeleted);
    }
}

public sealed class DigitalSignatureConfiguration : IEntityTypeConfiguration<DigitalSignature>
{
    public void Configure(EntityTypeBuilder<DigitalSignature> builder)
    {
        builder.ToTable("DigitalSignatures", "core");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property(x => x.CertificateSerialSnapshot).HasMaxLength(64).IsRequired();
        builder.Property(x => x.SignerPublicKeyPemSnapshot).IsRequired();
        builder.Property(x => x.SignerNameSnapshotAr).HasMaxLength(200).IsRequired();
        builder.Property(x => x.SignerTitleSnapshotAr).HasMaxLength(200).IsRequired();
        builder.Property(x => x.ActingForNameSnapshotAr).HasMaxLength(200);
        builder.Property(x => x.DocumentSha256).HasMaxLength(64).IsRequired();
        builder.Property(x => x.SignatureAlgorithm).HasMaxLength(40).IsRequired();
        builder.Property(x => x.SignatureBase64).IsRequired();
        builder.Property(x => x.AuthorityCaSealBase64).IsRequired();
        builder.Property(x => x.SignedQrPayload).HasMaxLength(1200).IsRequired();
        builder.Property(x => x.SignedHijriDate).HasMaxLength(20).IsRequired();
        builder.Property(x => x.SignedStoragePath).HasMaxLength(500);
        builder.Property(x => x.RevocationReasonAr).HasMaxLength(500);
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasIndex(x => x.CorrespondenceId);
        builder.HasIndex(x => x.AttachmentId);
        builder.HasIndex(x => x.DocumentSha256);
        builder.HasIndex(x => x.CertificateSerialSnapshot);

        builder.HasOne(x => x.Attachment)
            .WithMany()
            .HasForeignKey(x => x.AttachmentId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class AuthorityDelegationConfiguration : IEntityTypeConfiguration<AuthorityDelegation>
{
    public void Configure(EntityTypeBuilder<AuthorityDelegation> builder)
    {
        builder.ToTable("AuthorityDelegations", "core", t =>
            t.HasCheckConstraint("CK_AuthorityDelegations_DifferentUsers", "[DelegatorUserId] <> [DelegateUserId]"));
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property(x => x.ReasonAr).HasMaxLength(400).IsRequired();
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasIndex(x => new { x.DelegateUserId, x.IsCancelled, x.StartDateUtc, x.EndDateUtc });
        builder.HasIndex(x => x.DelegatorUserId);

        builder.HasOne(x => x.Department)
            .WithMany()
            .HasForeignKey(x => x.DepartmentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasQueryFilter(x => !x.IsDeleted);
    }
}

public sealed class CorrespondenceRecipientConfiguration : IEntityTypeConfiguration<CorrespondenceRecipient>
{
    public void Configure(EntityTypeBuilder<CorrespondenceRecipient> builder)
    {
        builder.ToTable("CorrespondenceRecipients", "core");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property(x => x.DeliveryRecipientName).HasMaxLength(200);
        builder.Property(x => x.DeliveryReceiptCode).HasMaxLength(80);
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasIndex(x => new { x.CorrespondenceId, x.ExternalEntityId })
            .IsUnique()
            .HasFilter("[IsDeleted] = 0");

        builder.HasOne(x => x.Correspondence)
            .WithMany(x => x.Recipients)
            .HasForeignKey(x => x.CorrespondenceId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.ExternalEntity)
            .WithMany()
            .HasForeignKey(x => x.ExternalEntityId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasQueryFilter(x => !x.IsDeleted);
    }
}
