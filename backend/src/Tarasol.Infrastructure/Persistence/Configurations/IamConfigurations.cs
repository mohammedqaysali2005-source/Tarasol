using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tarasol.Domain.Entities.Iam;

namespace Tarasol.Infrastructure.Persistence.Configurations;

public sealed class DepartmentConfiguration : IEntityTypeConfiguration<Department>
{
    public void Configure(EntityTypeBuilder<Department> builder)
    {
        builder.ToTable("Departments", "iam");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property(x => x.Code).HasMaxLength(20).IsRequired();
        builder.Property(x => x.NameAr).HasMaxLength(200).IsRequired();
        builder.Property(x => x.NameNormalized).HasMaxLength(200).IsRequired();
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasIndex(x => x.Code).IsUnique().HasFilter("[IsDeleted] = 0");
        builder.HasIndex(x => x.NameNormalized);

        builder.HasOne(x => x.ParentDepartment)
            .WithMany(x => x.ChildDepartments)
            .HasForeignKey(x => x.ParentDepartmentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasQueryFilter(x => !x.IsDeleted);
    }
}

public sealed class SectionConfiguration : IEntityTypeConfiguration<Section>
{
    public void Configure(EntityTypeBuilder<Section> builder)
    {
        builder.ToTable("Sections", "iam");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property(x => x.Code).HasMaxLength(20).IsRequired();
        builder.Property(x => x.NameAr).HasMaxLength(200).IsRequired();
        builder.Property(x => x.NameNormalized).HasMaxLength(200).IsRequired();
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasIndex(x => x.Code).IsUnique().HasFilter("[IsDeleted] = 0");
        builder.HasIndex(x => x.DepartmentId);

        builder.HasOne(x => x.Department)
            .WithMany(x => x.Sections)
            .HasForeignKey(x => x.DepartmentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasQueryFilter(x => !x.IsDeleted);
    }
}

public sealed class EmployeeConfiguration : IEntityTypeConfiguration<Employee>
{
    public void Configure(EntityTypeBuilder<Employee> builder)
    {
        builder.ToTable("Employees", "iam");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property(x => x.EmployeeNumber).HasMaxLength(30).IsRequired();
        builder.Property(x => x.FullNameAr).HasMaxLength(200).IsRequired();
        builder.Property(x => x.FullNameNormalized).HasMaxLength(200).IsRequired();
        builder.Property(x => x.JobTitleAr).HasMaxLength(150).IsRequired();
        builder.Property(x => x.Phone).HasMaxLength(50);
        builder.Property(x => x.Email).HasMaxLength(150);
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasIndex(x => x.EmployeeNumber).IsUnique().HasFilter("[IsDeleted] = 0");
        builder.HasIndex(x => x.FullNameNormalized);
        builder.HasIndex(x => new { x.DepartmentId, x.SectionId, x.IsActive });

        builder.HasOne(x => x.Department)
            .WithMany(x => x.Employees)
            .HasForeignKey(x => x.DepartmentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Section)
            .WithMany(x => x.Employees)
            .HasForeignKey(x => x.SectionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasQueryFilter(x => !x.IsDeleted);
    }
}

public sealed class RoleTemplateConfiguration : IEntityTypeConfiguration<RoleTemplate>
{
    public void Configure(EntityTypeBuilder<RoleTemplate> builder)
    {
        builder.ToTable("RoleTemplates", "iam");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property(x => x.Code).HasMaxLength(50).IsRequired();
        builder.Property(x => x.NameAr).HasMaxLength(150).IsRequired();
        builder.Property(x => x.DescriptionAr).HasMaxLength(500).IsRequired();
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasIndex(x => x.Code).IsUnique().HasFilter("[IsDeleted] = 0");
        builder.HasQueryFilter(x => !x.IsDeleted);
    }
}

public sealed class PermissionConfiguration : IEntityTypeConfiguration<Permission>
{
    public void Configure(EntityTypeBuilder<Permission> builder)
    {
        builder.ToTable("Permissions", "iam");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property(x => x.Code).HasMaxLength(80).IsRequired();
        builder.Property(x => x.NameAr).HasMaxLength(150).IsRequired();
        builder.Property(x => x.DescriptionAr).HasMaxLength(300).IsRequired();
        builder.HasIndex(x => x.Code).IsUnique();
    }
}

public sealed class RolePermissionConfiguration : IEntityTypeConfiguration<RolePermission>
{
    public void Configure(EntityTypeBuilder<RolePermission> builder)
    {
        builder.ToTable("RolePermissions", "iam");
        builder.HasKey(x => new { x.RoleTemplateId, x.PermissionId });

        builder.HasOne(x => x.RoleTemplate)
            .WithMany(x => x.RolePermissions)
            .HasForeignKey(x => x.RoleTemplateId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.Permission)
            .WithMany()
            .HasForeignKey(x => x.PermissionId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasQueryFilter(x => !x.RoleTemplate.IsDeleted);
    }
}

public sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("Users", "iam");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property(x => x.Username).HasMaxLength(80).IsRequired();
        builder.Property(x => x.ForensicTraceCode).HasMaxLength(16).IsRequired();
        builder.Property(x => x.PasswordHash).HasMaxLength(300).IsRequired();
        builder.Property(x => x.PasswordSalt).HasMaxLength(64).IsRequired();
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasIndex(x => x.Username).IsUnique().HasFilter("[IsDeleted] = 0");
        builder.HasIndex(x => x.ForensicTraceCode).IsUnique();
        builder.HasIndex(x => x.EmployeeId).IsUnique().HasFilter("[IsDeleted] = 0");

        builder.HasOne(x => x.Employee)
            .WithOne(x => x.User)
            .HasForeignKey<User>(x => x.EmployeeId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.RoleTemplate)
            .WithMany()
            .HasForeignKey(x => x.RoleTemplateId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasQueryFilter(x => !x.IsDeleted);
    }
}

public sealed class PasswordHistoryConfiguration : IEntityTypeConfiguration<PasswordHistory>
{
    public void Configure(EntityTypeBuilder<PasswordHistory> builder)
    {
        builder.ToTable("PasswordHistories", "iam");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property(x => x.PasswordHash).HasMaxLength(300).IsRequired();
        builder.Property(x => x.PasswordSalt).HasMaxLength(64).IsRequired();
        builder.HasIndex(x => new { x.UserId, x.CreatedAtUtc });

        builder.HasOne(x => x.User)
            .WithMany(x => x.PasswordHistories)
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasQueryFilter(x => !x.User.IsDeleted);
    }
}

public sealed class UserPermissionOverrideConfiguration : IEntityTypeConfiguration<UserPermissionOverride>
{
    public void Configure(EntityTypeBuilder<UserPermissionOverride> builder)
    {
        builder.ToTable("UserPermissionOverrides", "iam");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property(x => x.ReasonAr).HasMaxLength(400).IsRequired();
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasIndex(x => new { x.UserId, x.PermissionId }).IsUnique().HasFilter("[IsDeleted] = 0");

        builder.HasOne(x => x.User)
            .WithMany(x => x.PermissionOverrides)
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.Permission)
            .WithMany()
            .HasForeignKey(x => x.PermissionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasQueryFilter(x => !x.IsDeleted);
    }
}

public sealed class UserSessionConfiguration : IEntityTypeConfiguration<UserSession>
{
    public void Configure(EntityTypeBuilder<UserSession> builder)
    {
        builder.ToTable("UserSessions", "iam");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property(x => x.SessionTokenJti).HasMaxLength(64).IsRequired();
        builder.Property(x => x.RefreshTokenHash).HasMaxLength(128).IsRequired();
        builder.Property(x => x.PreviousRefreshTokenHash).HasMaxLength(128);
        builder.Property(x => x.ClientApp).HasMaxLength(30).IsRequired();
        builder.Property(x => x.DeviceName).HasMaxLength(150).IsRequired();
        builder.Property(x => x.IpAddress).HasMaxLength(64).IsRequired();
        builder.Property(x => x.UserAgent).HasMaxLength(300);
        builder.Property(x => x.RevokedReason).HasMaxLength(200);

        builder.HasIndex(x => x.SessionTokenJti).IsUnique();
        builder.HasIndex(x => x.RefreshTokenHash).IsUnique();
        builder.HasIndex(x => new { x.UserId, x.IsRevoked });

        builder.HasOne(x => x.User)
            .WithMany(x => x.Sessions)
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasQueryFilter(x => !x.User.IsDeleted);
    }
}

public sealed class UserYearAccessConfiguration : IEntityTypeConfiguration<UserYearAccess>
{
    public void Configure(EntityTypeBuilder<UserYearAccess> builder)
    {
        builder.ToTable("UserYearAccess", "iam");
        builder.HasKey(x => new { x.UserId, x.HijriYear });

        builder.HasOne(x => x.User)
            .WithMany(x => x.YearAccesses)
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasQueryFilter(x => !x.User.IsDeleted);
    }
}

public sealed class GovernanceChangeRequestConfiguration : IEntityTypeConfiguration<GovernanceChangeRequest>
{
    public void Configure(EntityTypeBuilder<GovernanceChangeRequest> builder)
    {
        builder.ToTable("GovernanceChangeRequests", "iam", t =>
        {
            t.HasCheckConstraint(
                "CK_GovernanceChangeRequests_MakerChecker",
                "[ReviewedByUserId] IS NULL OR [ReviewedByUserId] <> [RequestedByUserId]");
        });
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property(x => x.RequestNumber).HasMaxLength(40).IsRequired();
        builder.Property(x => x.TargetEntityName).HasMaxLength(100).IsRequired();
        builder.Property(x => x.TargetEntityId).HasMaxLength(100);
        builder.Property(x => x.JustificationAr).HasMaxLength(500).IsRequired();
        builder.Property(x => x.ReviewNotesAr).HasMaxLength(500);
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasIndex(x => x.RequestNumber).IsUnique().HasFilter("[IsDeleted] = 0");
        builder.HasIndex(x => new { x.Status, x.RequestedAtUtc });
        builder.HasQueryFilter(x => !x.IsDeleted);
    }
}

public sealed class UserSignatureProfileConfiguration : IEntityTypeConfiguration<UserSignatureProfile>
{
    public void Configure(EntityTypeBuilder<UserSignatureProfile> builder)
    {
        builder.ToTable("UserSignatureProfiles", "iam");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property(x => x.PrintedTitleAr).HasMaxLength(200).IsRequired();
        builder.Property(x => x.VisualSignaturePath).HasMaxLength(500);
        builder.Property(x => x.VisualSignatureSha256).HasMaxLength(64);
        builder.Property(x => x.CertificateSerial).HasMaxLength(64).IsRequired();
        builder.Property(x => x.RevocationReasonAr).HasMaxLength(500);
        builder.Property(x => x.PublicKeyPem).IsRequired();
        builder.Property(x => x.EncryptedPrivateKeyBlob).IsRequired();
        builder.Property(x => x.SigningPinHash).HasMaxLength(300).IsRequired();
        builder.Property(x => x.SigningPinSalt).HasMaxLength(64).IsRequired();
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasIndex(x => x.UserId).IsUnique();
        builder.HasIndex(x => x.CertificateSerial).IsUnique();

        builder.HasOne(x => x.User)
            .WithOne()
            .HasForeignKey<UserSignatureProfile>(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.OfficialStamp)
            .WithMany()
            .HasForeignKey(x => x.OfficialStampId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasQueryFilter(x => !x.User.IsDeleted);
    }
}
