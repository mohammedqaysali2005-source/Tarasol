-- ============================================================================
-- TarasolDb — 01_audit_permissions_and_views.sql
-- Post-Migration SQL Objects: Atomic Sequences, Conditional FTS, Append-Only Audit,
-- Restricted App Principal & Dapper Reporting Views
-- ============================================================================

USE [TarasolDb];
GO

-- 1. Fiscal Hijri SQL Sequences are provisioned dynamically per fiscal year by IFiscalSequenceManager
GO

-- 2. Conditional Full-Text Catalog & Full-Text Indexes (SQL Server instances with FTS installed)
IF SERVERPROPERTY('IsFullTextInstalled') = 1
BEGIN
    IF NOT EXISTS (SELECT 1 FROM sys.fulltext_catalogs WHERE name = N'TarasolFtsCatalog')
    BEGIN
        CREATE FULLTEXT CATALOG [TarasolFtsCatalog] AS DEFAULT;
    END

    IF OBJECT_ID(N'[core].[Correspondences]', N'U') IS NOT NULL
       AND NOT EXISTS (SELECT 1 FROM sys.fulltext_indexes WHERE object_id = OBJECT_ID(N'[core].[Correspondences]'))
    BEGIN
        DECLARE @pkCorr SYSNAME;
        SELECT @pkCorr = kc.name
        FROM sys.key_constraints kc
        WHERE kc.parent_object_id = OBJECT_ID(N'[core].[Correspondences]') AND kc.type = 'PK';
        IF @pkCorr IS NOT NULL
        BEGIN
            DECLARE @ftsSql1 NVARCHAR(MAX) = N'CREATE FULLTEXT INDEX ON [core].[Correspondences]([Subject] LANGUAGE 1025, [SubjectNormalized] LANGUAGE 1025, [SummaryAr] LANGUAGE 1025, [SearchTags] LANGUAGE 1025) KEY INDEX [' + @pkCorr + N'] ON [TarasolFtsCatalog];';
            EXEC sp_executesql @ftsSql1;
        END
    END

    IF OBJECT_ID(N'[core].[CorrespondenceNotes]', N'U') IS NOT NULL
       AND NOT EXISTS (SELECT 1 FROM sys.fulltext_indexes WHERE object_id = OBJECT_ID(N'[core].[CorrespondenceNotes]'))
    BEGIN
        DECLARE @pkNote SYSNAME;
        SELECT @pkNote = kc.name
        FROM sys.key_constraints kc
        WHERE kc.parent_object_id = OBJECT_ID(N'[core].[CorrespondenceNotes]') AND kc.type = 'PK';
        IF @pkNote IS NOT NULL
        BEGIN
            DECLARE @ftsSql2 NVARCHAR(MAX) = N'CREATE FULLTEXT INDEX ON [core].[CorrespondenceNotes]([NoteText] LANGUAGE 1025, [NoteNormalized] LANGUAGE 1025) KEY INDEX [' + @pkNote + N'] ON [TarasolFtsCatalog];';
            EXEC sp_executesql @ftsSql2;
        END
    END

    IF OBJECT_ID(N'[core].[ExternalEntities]', N'U') IS NOT NULL
       AND NOT EXISTS (SELECT 1 FROM sys.fulltext_indexes WHERE object_id = OBJECT_ID(N'[core].[ExternalEntities]'))
    BEGIN
        DECLARE @pkExt SYSNAME;
        SELECT @pkExt = kc.name
        FROM sys.key_constraints kc
        WHERE kc.parent_object_id = OBJECT_ID(N'[core].[ExternalEntities]') AND kc.type = 'PK';
        IF @pkExt IS NOT NULL
        BEGIN
            DECLARE @ftsSql3 NVARCHAR(MAX) = N'CREATE FULLTEXT INDEX ON [core].[ExternalEntities]([NameAr] LANGUAGE 1025, [NameNormalized] LANGUAGE 1025) KEY INDEX [' + @pkExt + N'] ON [TarasolFtsCatalog];';
            EXEC sp_executesql @ftsSql3;
        END
    END
END
GO

-- 3. Database Application Principal + Append-Only Audit Safeguard
IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = N'TarasolAppUser')
BEGIN
    CREATE USER [TarasolAppUser] WITHOUT LOGIN;
END
GO

GRANT SELECT, INSERT, UPDATE, DELETE ON SCHEMA::[iam]     TO [TarasolAppUser];
GRANT SELECT, INSERT, UPDATE, DELETE ON SCHEMA::[core]    TO [TarasolAppUser];
GRANT SELECT, INSERT, UPDATE, DELETE ON SCHEMA::[dms]     TO [TarasolAppUser];
GRANT SELECT, INSERT, UPDATE, DELETE ON SCHEMA::[config]  TO [TarasolAppUser];
GRANT SELECT, INSERT, UPDATE, DELETE ON SCHEMA::[ops]     TO [TarasolAppUser];
GRANT SELECT, INSERT                 ON SCHEMA::[reports] TO [TarasolAppUser];
GRANT UPDATE, DELETE ON [reports].[ReportDefinitions]     TO [TarasolAppUser];
GRANT SELECT, INSERT                 ON SCHEMA::[audit]   TO [TarasolAppUser];
DENY  UPDATE, DELETE                 ON SCHEMA::[audit]   TO [TarasolAppUser];
DENY  UPDATE, DELETE ON [reports].[DocumentPrintLogs]     TO [TarasolAppUser];
DENY  UPDATE, DELETE ON [core].[DigitalSignatures]        TO [TarasolAppUser];
GO

-- Permit only the documented valid-to-revoked transition through a controlled procedure.
CREATE OR ALTER PROCEDURE [core].[RevokeDigitalSignaturesForReissue]
    @CorrespondenceId UNIQUEIDENTIFIER,
    @ReasonAr NVARCHAR(500),
    @ActorUserId UNIQUEIDENTIFIER,
    @UtcNow DATETIME2(7)
WITH EXECUTE AS OWNER
AS
BEGIN
    SET NOCOUNT ON;

    IF NULLIF(LTRIM(RTRIM(@ReasonAr)), N'') IS NULL
        THROW 51000, N'يلزم توضيح سبب إبطال التوقيع لإصدار نسخة مصححة.', 1;

    UPDATE [core].[DigitalSignatures]
    SET [Status] = 2,
        [RevokedAtUtc] = @UtcNow,
        [RevocationReasonAr] = LEFT(LTRIM(RTRIM(@ReasonAr)), 500),
        [UpdatedAtUtc] = TODATETIMEOFFSET(@UtcNow, '+00:00'),
        [UpdatedByUserId] = @ActorUserId
    WHERE [CorrespondenceId] = @CorrespondenceId
      AND [Status] = 1
      AND [IsDeleted] = 0;
END
GO

GRANT EXECUTE ON [core].[RevokeDigitalSignaturesForReissue] TO [TarasolAppUser];
GO

-- 4. Immutability Triggers (defense-in-depth even for privileged roles)
CREATE OR ALTER TRIGGER [audit].[TR_AuditLogs_Immutable]
ON [audit].[AuditLogs]
AFTER UPDATE, DELETE
AS
BEGIN
    SET NOCOUNT ON;
    RAISERROR (N'جدول audit.AuditLogs للقراءة والإلحاق فقط ويُمنع تعديله أو حذفه.', 16, 1);
    ROLLBACK TRANSACTION;
END
GO

CREATE OR ALTER TRIGGER [audit].[TR_LoginLogs_Immutable]
ON [audit].[LoginLogs]
AFTER UPDATE, DELETE
AS
BEGIN
    SET NOCOUNT ON;
    RAISERROR (N'جدول audit.LoginLogs للقراءة والإلحاق فقط ويُمنع تعديله أو حذفه.', 16, 1);
    ROLLBACK TRANSACTION;
END
GO

CREATE OR ALTER TRIGGER [reports].[TR_DocumentPrintLogs_Immutable]
ON [reports].[DocumentPrintLogs]
AFTER UPDATE, DELETE
AS
BEGIN
    SET NOCOUNT ON;
    RAISERROR (N'جدول reports.DocumentPrintLogs سجل طباعة غير قابل للتعديل أو الحذف.', 16, 1);
    ROLLBACK TRANSACTION;
END
GO

CREATE OR ALTER TRIGGER [audit].[TR_AttachmentAccessLogs_Immutable]
ON [audit].[AttachmentAccessLogs]
AFTER UPDATE, DELETE
AS
BEGIN
    SET NOCOUNT ON;
    RAISERROR (N'جدول audit.AttachmentAccessLogs سجل وصول جنائي غير قابل للتعديل أو الحذف.', 16, 1);
    ROLLBACK TRANSACTION;
END
GO

-- 5. Optimized Dapper Reporting Views
CREATE OR ALTER VIEW [reports].[vw_CorrespondenceRegister]
AS
SELECT
    c.Id,
    c.RegistryNumber,
    c.SequenceNumber,
    c.HijriYear,
    c.Direction,
    c.ClassificationAr,
    c.SourceTypeAr,
    c.Subject,
    c.SubjectNormalized,
    c.SearchTagsNormalized,
    c.Status,
    c.Priority,
    c.SecrecyLevel,
    c.RegisteredAtUtc,
    c.RegisteredHijriDate,
    c.DueDateUtc,
    c.DueDateHijri,
    c.IsRoutingLocked,
    c.LockReason,
    c.NeedsReply,
    c.ReplyStatusAr,
    c.IsDelivered,
    c.DeliveredAtUtc,
    c.IsSettled,
    c.SettledAtUtc,
    c.RelatedCorrespondenceId,
    c.OwnerDepartmentId,
    d.NameAr AS OwnerDepartmentNameAr,
    c.OwnerSectionId,
    s.NameAr AS OwnerSectionNameAr,
    c.AssignedEmployeeId,
    e.FullNameAr AS AssignedEmployeeNameAr,
    c.CurrentHolderDepartmentId,
    dh.NameAr AS CurrentHolderDepartmentNameAr,
    c.CurrentHolderEmployeeId,
    eh.FullNameAr AS CurrentHolderEmployeeNameAr,
    c.WaitingMode,
    c.ElectronicallyArchivedAtUtc,
    c.ExternalEntityId,
    ext.NameAr AS ExternalEntityNameAr,
    ext.EntityTypeAr AS ExternalEntityTypeAr,
    ext.GovernorateAr AS ExternalEntityGovernorateAr,
    c.ExternalReferenceNumber,
    (SELECT COUNT(1) FROM [dms].[Attachments] a WHERE a.CorrespondenceId = c.Id AND a.IsDeleted = 0) AS AttachmentCount,
    (SELECT COUNT(1) FROM [core].[CorrespondenceRoutings] r WHERE r.CorrespondenceId = c.Id AND r.IsDeleted = 0) AS RoutingCount,
    (SELECT COUNT(1) FROM [core].[CorrespondenceRecipients] cr WHERE cr.CorrespondenceId = c.Id AND cr.IsDeleted = 0) AS RecipientsCount,
    (SELECT STRING_AGG(e2.NameAr + CASE WHEN cr2.RecipientRole = 2 THEN N' (صورة)' ELSE N' (أصل)' END, N'، ')
     FROM [core].[CorrespondenceRecipients] cr2
     INNER JOIN [core].[ExternalEntities] e2 ON cr2.ExternalEntityId = e2.Id
     WHERE cr2.CorrespondenceId = c.Id AND cr2.IsDeleted = 0) AS RecipientsSummaryAr
FROM [core].[Correspondences] c
INNER JOIN [iam].[Departments] d ON c.OwnerDepartmentId = d.Id
LEFT JOIN  [iam].[Sections] s ON c.OwnerSectionId = s.Id
LEFT JOIN  [iam].[Employees] e ON c.AssignedEmployeeId = e.Id
LEFT JOIN  [iam].[Departments] dh ON c.CurrentHolderDepartmentId = dh.Id
LEFT JOIN  [iam].[Employees] eh ON c.CurrentHolderEmployeeId = eh.Id
LEFT JOIN  [core].[ExternalEntities] ext ON c.ExternalEntityId = ext.Id
WHERE c.IsDeleted = 0;
GO

CREATE OR ALTER VIEW [reports].[vw_RoutingAuditTrail]
AS
SELECT
    r.Id AS RoutingId,
    r.CorrespondenceId,
    c.RegistryNumber,
    c.Subject,
    c.HijriYear,
    c.Priority,
    c.SecrecyLevel,
    r.SequenceOrder,
    r.FromUserId,
    uFrom.Username AS FromUsername,
    eFrom.FullNameAr AS FromEmployeeNameAr,
    dFrom.NameAr AS FromDepartmentNameAr,
    r.ToDepartmentId,
    dTo.NameAr AS ToDepartmentNameAr,
    r.ToSectionId,
    sTo.NameAr AS ToSectionNameAr,
    r.ToEmployeeId,
    eTo.FullNameAr AS ToEmployeeNameAr,
    r.IsPrimary,
    r.ActionType,
    r.RoutingMode,
    r.ParentRoutingId,
    r.BatchGroupId,
    r.InstructionText,
    r.ReplyText,
    r.ReturnReason,
    r.Status AS RoutingStatus,
    r.SentAtUtc,
    r.SentHijriDate,
    r.ReceivedAtUtc,
    r.RepliedAtUtc,
    r.ArchivedCopyAtUtc,
    r.CompletedAtUtc,
    r.StepDueDateUtc,
    r.DeliveryManifestNumber,
    r.EscalationLevel
FROM [core].[CorrespondenceRoutings] r
INNER JOIN [core].[Correspondences] c ON r.CorrespondenceId = c.Id
INNER JOIN [iam].[Departments] dFrom ON r.FromDepartmentId = dFrom.Id
INNER JOIN [iam].[Departments] dTo ON r.ToDepartmentId = dTo.Id
LEFT JOIN  [iam].[Users] uFrom ON r.FromUserId = uFrom.Id
LEFT JOIN  [iam].[Employees] eFrom ON uFrom.EmployeeId = eFrom.Id
LEFT JOIN  [iam].[Sections] sTo ON r.ToSectionId = sTo.Id
LEFT JOIN  [iam].[Employees] eTo ON r.ToEmployeeId = eTo.Id
WHERE r.IsDeleted = 0 AND c.IsDeleted = 0;
GO

CREATE OR ALTER VIEW [reports].[vw_SlaComplianceMetrics]
AS
SELECT
    c.Id AS CorrespondenceId,
    c.RegistryNumber,
    c.HijriYear,
    c.Direction,
    c.Priority,
    c.Status,
    c.SecrecyLevel,
    c.OwnerDepartmentId,
    d.NameAr AS DepartmentNameAr,
    c.RegisteredAtUtc,
    c.DueDateUtc,
    c.IsSettled,
    c.SettledAtUtc,
    DATEDIFF(HOUR, c.RegisteredAtUtc, COALESCE(c.SettledAtUtc, SYSUTCDATETIME())) AS ElapsedHours,
    CASE
        WHEN c.DueDateUtc IS NULL THEN N'غير محدد'
        WHEN c.IsSettled = 1 AND c.SettledAtUtc <= c.DueDateUtc THEN N'منجز ضمن المهلة'
        WHEN c.IsSettled = 1 AND c.SettledAtUtc > c.DueDateUtc THEN N'منجز بتأخير'
        WHEN c.IsSettled = 0 AND SYSUTCDATETIME() > c.DueDateUtc THEN N'متأخر عن المهلة'
        ELSE N'ضمن المهلة الجارية'
    END AS SlaComplianceStateAr,
    CASE
        WHEN c.DueDateUtc IS NOT NULL AND (
            (c.IsSettled = 1 AND c.SettledAtUtc > c.DueDateUtc) OR
            (c.IsSettled = 0 AND SYSUTCDATETIME() > c.DueDateUtc)
        ) THEN 1 ELSE 0
    END AS IsOverdue
FROM [core].[Correspondences] c
INNER JOIN [iam].[Departments] d ON c.OwnerDepartmentId = d.Id
WHERE c.IsDeleted = 0;
GO
