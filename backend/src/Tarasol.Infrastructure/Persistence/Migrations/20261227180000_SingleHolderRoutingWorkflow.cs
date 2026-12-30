using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Tarasol.Infrastructure.Persistence;

#nullable disable

namespace Tarasol.Infrastructure.Persistence.Migrations
{
    [DbContext(typeof(TarasolDbContext))]
    [Migration("20261227180000_SingleHolderRoutingWorkflow")]
    public partial class SingleHolderRoutingWorkflow : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 1. Single-holder custody & waiting-state columns on core.Correspondences
            migrationBuilder.AddColumn<Guid>(name: "CurrentHolderDepartmentId", schema: "core", table: "Correspondences", type: "uniqueidentifier", nullable: true);
            migrationBuilder.AddColumn<Guid>(name: "CurrentHolderSectionId", schema: "core", table: "Correspondences", type: "uniqueidentifier", nullable: true);
            migrationBuilder.AddColumn<Guid>(name: "CurrentHolderEmployeeId", schema: "core", table: "Correspondences", type: "uniqueidentifier", nullable: true);
            migrationBuilder.AddColumn<Guid>(name: "CurrentHolderUserId", schema: "core", table: "Correspondences", type: "uniqueidentifier", nullable: true);
            migrationBuilder.AddColumn<DateTime>(name: "CurrentHolderSinceUtc", schema: "core", table: "Correspondences", type: "datetime2(7)", nullable: true);
            migrationBuilder.AddColumn<Guid>(name: "CurrentHolderRoutingId", schema: "core", table: "Correspondences", type: "uniqueidentifier", nullable: true);
            migrationBuilder.AddColumn<Guid>(name: "WaitingBatchGroupId", schema: "core", table: "Correspondences", type: "uniqueidentifier", nullable: true);
            migrationBuilder.AddColumn<byte>(name: "WaitingMode", schema: "core", table: "Correspondences", type: "tinyint", nullable: true);
            migrationBuilder.AddColumn<Guid>(name: "WaitingReturnToDepartmentId", schema: "core", table: "Correspondences", type: "uniqueidentifier", nullable: true);
            migrationBuilder.AddColumn<Guid>(name: "WaitingReturnToSectionId", schema: "core", table: "Correspondences", type: "uniqueidentifier", nullable: true);
            migrationBuilder.AddColumn<Guid>(name: "WaitingReturnToEmployeeId", schema: "core", table: "Correspondences", type: "uniqueidentifier", nullable: true);
            migrationBuilder.AddColumn<Guid>(name: "WaitingReturnToUserId", schema: "core", table: "Correspondences", type: "uniqueidentifier", nullable: true);
            migrationBuilder.AddColumn<Guid>(name: "WaitingReturnToRoutingId", schema: "core", table: "Correspondences", type: "uniqueidentifier", nullable: true);
            migrationBuilder.AddColumn<DateTime>(name: "ElectronicallyArchivedAtUtc", schema: "core", table: "Correspondences", type: "datetime2(7)", nullable: true);
            migrationBuilder.AddColumn<Guid>(name: "ElectronicallyArchivedByUserId", schema: "core", table: "Correspondences", type: "uniqueidentifier", nullable: true);

            // 2. Routing mode, parent chain, delegation audit, reply, return, and archived-copy columns on core.CorrespondenceRoutings
            migrationBuilder.AddColumn<byte>(name: "RoutingMode", schema: "core", table: "CorrespondenceRoutings", type: "tinyint", nullable: false, defaultValue: (byte)1);
            migrationBuilder.AddColumn<Guid>(name: "ParentRoutingId", schema: "core", table: "CorrespondenceRoutings", type: "uniqueidentifier", nullable: true);
            migrationBuilder.AddColumn<Guid>(name: "BatchGroupId", schema: "core", table: "CorrespondenceRoutings", type: "uniqueidentifier", nullable: true);
            migrationBuilder.AddColumn<Guid>(name: "ReceivedByUserId", schema: "core", table: "CorrespondenceRoutings", type: "uniqueidentifier", nullable: true);
            migrationBuilder.AddColumn<Guid>(name: "ActedOnBehalfOfUserId", schema: "core", table: "CorrespondenceRoutings", type: "uniqueidentifier", nullable: true);
            migrationBuilder.AddColumn<Guid>(name: "ReceivedOnBehalfOfUserId", schema: "core", table: "CorrespondenceRoutings", type: "uniqueidentifier", nullable: true);
            migrationBuilder.AddColumn<DateTime>(name: "RepliedAtUtc", schema: "core", table: "CorrespondenceRoutings", type: "datetime2(7)", nullable: true);
            migrationBuilder.AddColumn<Guid>(name: "RepliedByUserId", schema: "core", table: "CorrespondenceRoutings", type: "uniqueidentifier", nullable: true);
            migrationBuilder.AddColumn<Guid>(name: "RepliedOnBehalfOfUserId", schema: "core", table: "CorrespondenceRoutings", type: "uniqueidentifier", nullable: true);
            migrationBuilder.AddColumn<string>(name: "ReplyText", schema: "core", table: "CorrespondenceRoutings", type: "nvarchar(2000)", maxLength: 2000, nullable: true);
            migrationBuilder.AddColumn<string>(name: "ReturnReason", schema: "core", table: "CorrespondenceRoutings", type: "nvarchar(1000)", maxLength: 1000, nullable: true);
            migrationBuilder.AddColumn<DateTime>(name: "ArchivedCopyAtUtc", schema: "core", table: "CorrespondenceRoutings", type: "datetime2(7)", nullable: true);
            migrationBuilder.AddColumn<Guid>(name: "ArchivedCopyByUserId", schema: "core", table: "CorrespondenceRoutings", type: "uniqueidentifier", nullable: true);
            migrationBuilder.AddColumn<Guid>(name: "ArchivedCopyOnBehalfOfUserId", schema: "core", table: "CorrespondenceRoutings", type: "uniqueidentifier", nullable: true);

            // 3. Indexes for fast single-holder queues & timeline nesting
            migrationBuilder.CreateIndex(
                name: "IX_Correspondences_CurrentHolderDepartmentId_CurrentHolderEmployeeId_Status",
                schema: "core",
                table: "Correspondences",
                columns: new[] { "CurrentHolderDepartmentId", "CurrentHolderEmployeeId", "Status" },
                filter: "[IsDeleted] = 0 AND [CurrentHolderDepartmentId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Correspondences_WaitingBatchGroupId",
                schema: "core",
                table: "Correspondences",
                column: "WaitingBatchGroupId",
                filter: "[IsDeleted] = 0 AND [WaitingBatchGroupId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_CorrespondenceRoutings_BatchGroupId",
                schema: "core",
                table: "CorrespondenceRoutings",
                column: "BatchGroupId",
                filter: "[IsDeleted] = 0 AND [BatchGroupId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_CorrespondenceRoutings_ParentRoutingId",
                schema: "core",
                table: "CorrespondenceRoutings",
                column: "ParentRoutingId",
                filter: "[IsDeleted] = 0 AND [ParentRoutingId] IS NOT NULL");

            // 4. Configurable RoutingRules & TrackingRules tables (default: routing allowed for all)
            migrationBuilder.CreateTable(
                name: "RoutingRules",
                schema: "config",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    FromDepartmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    FromRoleCode = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: true),
                    ToDepartmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ToRoleCode = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: true),
                    AllowExclusive = table.Column<bool>(type: "bit", nullable: false),
                    AllowSharedNeedsReply = table.Column<bool>(type: "bit", nullable: false),
                    AllowSharedForInfo = table.Column<bool>(type: "bit", nullable: false),
                    AllowInternalAssignment = table.Column<bool>(type: "bit", nullable: false),
                    IsAllowed = table.Column<bool>(type: "bit", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    NotesAr = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false),
                    DeletedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: true),
                    DeletedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RoutingRules", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RoutingRules_IsActive_IsAllowed_FromDepartmentId_ToDepartmentId",
                schema: "config",
                table: "RoutingRules",
                columns: new[] { "IsActive", "IsAllowed", "FromDepartmentId", "ToDepartmentId" });

            migrationBuilder.CreateTable(
                name: "TrackingRules",
                schema: "config",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    DepartmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RoleCode = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: true),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CanViewAllTimelines = table.Column<bool>(type: "bit", nullable: false),
                    CanAssignInternally = table.Column<bool>(type: "bit", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    NotesAr = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false),
                    DeletedAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: true),
                    DeletedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TrackingRules", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TrackingRules_IsActive_DepartmentId_RoleCode_UserId",
                schema: "config",
                table: "TrackingRules",
                columns: new[] { "IsActive", "DepartmentId", "RoleCode", "UserId" });

            // 5. Idempotent backfill for existing correspondences and routings (zero records deleted!)
            migrationBuilder.Sql(@"
-- Classify existing CcCopy (ActionType = 4) rows as SharedForInfo (RoutingMode = 3)
UPDATE [core].[CorrespondenceRoutings]
SET [RoutingMode] = CASE WHEN [ActionType] = 4 THEN 3 ELSE 1 END
WHERE [RoutingMode] = 1 AND [ActionType] = 4;

-- Chain ParentRoutingId sequentially across primary hops ordered by SequenceOrder
WITH RankedPrimary AS (
    SELECT
        r.[Id],
        LAG(r.[Id]) OVER (PARTITION BY r.[CorrespondenceId] ORDER BY r.[SequenceOrder], r.[SentAtUtc], r.[Id]) AS PrevId
    FROM [core].[CorrespondenceRoutings] r
    WHERE r.[IsDeleted] = 0 AND r.[IsPrimary] = 1 AND r.[ActionType] <> 4
)
UPDATE r
SET r.[ParentRoutingId] = rp.PrevId
FROM [core].[CorrespondenceRoutings] r
INNER JOIN RankedPrimary rp ON r.[Id] = rp.[Id]
WHERE r.[ParentRoutingId] IS NULL AND rp.PrevId IS NOT NULL;

-- Mark superseded earlier primary hops on open correspondences as Completed (preserving full history)
WITH RankedOpen AS (
    SELECT
        r.[Id],
        ROW_NUMBER() OVER (PARTITION BY r.[CorrespondenceId] ORDER BY r.[SequenceOrder] DESC, r.[SentAtUtc] DESC, r.[Id] DESC) AS rn
    FROM [core].[CorrespondenceRoutings] r
    INNER JOIN [core].[Correspondences] c ON c.[Id] = r.[CorrespondenceId]
    WHERE r.[IsDeleted] = 0 AND r.[IsPrimary] = 1 AND r.[ActionType] <> 4
      AND c.[Status] NOT IN (6, 7, 8)
)
UPDATE r
SET r.[Status] = 4,
    r.[CompletedAtUtc] = COALESCE(r.[CompletedAtUtc], SYSUTCDATETIME())
FROM [core].[CorrespondenceRoutings] r
INNER JOIN RankedOpen ro ON r.[Id] = ro.[Id]
WHERE ro.rn > 1 AND r.[Status] IN (1, 2, 3, 6);

-- Assign CurrentHolder* on open correspondences with a primary routing to the latest primary recipient
WITH LatestPrimary AS (
    SELECT
        r.[CorrespondenceId],
        r.[Id] AS RoutingId,
        r.[ToDepartmentId],
        r.[ToSectionId],
        r.[ToEmployeeId],
        r.[SentAtUtc],
        ROW_NUMBER() OVER (PARTITION BY r.[CorrespondenceId] ORDER BY r.[SequenceOrder] DESC, r.[SentAtUtc] DESC, r.[Id] DESC) AS rn
    FROM [core].[CorrespondenceRoutings] r
    WHERE r.[IsDeleted] = 0 AND r.[IsPrimary] = 1 AND r.[ActionType] <> 4
)
UPDATE c
SET c.[CurrentHolderDepartmentId] = lp.[ToDepartmentId],
    c.[CurrentHolderSectionId] = lp.[ToSectionId],
    c.[CurrentHolderEmployeeId] = COALESCE(lp.[ToEmployeeId], s.[HeadEmployeeId], d.[ManagerEmployeeId]),
    c.[CurrentHolderUserId] = u.[Id],
    c.[CurrentHolderRoutingId] = lp.[RoutingId],
    c.[CurrentHolderSinceUtc] = lp.[SentAtUtc]
FROM [core].[Correspondences] c
INNER JOIN LatestPrimary lp ON lp.[CorrespondenceId] = c.[Id] AND lp.rn = 1
LEFT JOIN [iam].[Sections] s ON s.[Id] = lp.[ToSectionId]
LEFT JOIN [iam].[Departments] d ON d.[Id] = lp.[ToDepartmentId]
OUTER APPLY (
    SELECT TOP 1 usr.[Id]
    FROM [iam].[Users] usr
    WHERE usr.[IsDeleted] = 0 AND usr.[IsActive] = 1
      AND usr.[EmployeeId] = COALESCE(lp.[ToEmployeeId], s.[HeadEmployeeId], d.[ManagerEmployeeId])
) u
WHERE c.[Status] NOT IN (6, 7, 8)
  AND c.[CurrentHolderDepartmentId] IS NULL;

-- Assign CurrentHolder* on open correspondences that have no primary routings yet to their creator/owner
UPDATE c
SET c.[CurrentHolderDepartmentId] = c.[OwnerDepartmentId],
    c.[CurrentHolderSectionId] = c.[OwnerSectionId],
    c.[CurrentHolderEmployeeId] = c.[AssignedEmployeeId],
    c.[CurrentHolderUserId] = c.[RegisteredByUserId],
    c.[CurrentHolderSinceUtc] = c.[RegisteredAtUtc]
FROM [core].[Correspondences] c
WHERE c.[Status] NOT IN (6, 7, 8)
  AND c.[CurrentHolderDepartmentId] IS NULL;
");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "RoutingRules", schema: "config");
            migrationBuilder.DropTable(name: "TrackingRules", schema: "config");

            migrationBuilder.DropIndex(name: "IX_Correspondences_CurrentHolderDepartmentId_CurrentHolderEmployeeId_Status", schema: "core", table: "Correspondences");
            migrationBuilder.DropIndex(name: "IX_Correspondences_WaitingBatchGroupId", schema: "core", table: "Correspondences");
            migrationBuilder.DropIndex(name: "IX_CorrespondenceRoutings_BatchGroupId", schema: "core", table: "CorrespondenceRoutings");
            migrationBuilder.DropIndex(name: "IX_CorrespondenceRoutings_ParentRoutingId", schema: "core", table: "CorrespondenceRoutings");

            migrationBuilder.DropColumn(name: "CurrentHolderDepartmentId", schema: "core", table: "Correspondences");
            migrationBuilder.DropColumn(name: "CurrentHolderSectionId", schema: "core", table: "Correspondences");
            migrationBuilder.DropColumn(name: "CurrentHolderEmployeeId", schema: "core", table: "Correspondences");
            migrationBuilder.DropColumn(name: "CurrentHolderUserId", schema: "core", table: "Correspondences");
            migrationBuilder.DropColumn(name: "CurrentHolderSinceUtc", schema: "core", table: "Correspondences");
            migrationBuilder.DropColumn(name: "CurrentHolderRoutingId", schema: "core", table: "Correspondences");
            migrationBuilder.DropColumn(name: "WaitingBatchGroupId", schema: "core", table: "Correspondences");
            migrationBuilder.DropColumn(name: "WaitingMode", schema: "core", table: "Correspondences");
            migrationBuilder.DropColumn(name: "WaitingReturnToDepartmentId", schema: "core", table: "Correspondences");
            migrationBuilder.DropColumn(name: "WaitingReturnToSectionId", schema: "core", table: "Correspondences");
            migrationBuilder.DropColumn(name: "WaitingReturnToEmployeeId", schema: "core", table: "Correspondences");
            migrationBuilder.DropColumn(name: "WaitingReturnToUserId", schema: "core", table: "Correspondences");
            migrationBuilder.DropColumn(name: "WaitingReturnToRoutingId", schema: "core", table: "Correspondences");
            migrationBuilder.DropColumn(name: "ElectronicallyArchivedAtUtc", schema: "core", table: "Correspondences");
            migrationBuilder.DropColumn(name: "ElectronicallyArchivedByUserId", schema: "core", table: "Correspondences");

            migrationBuilder.DropColumn(name: "RoutingMode", schema: "core", table: "CorrespondenceRoutings");
            migrationBuilder.DropColumn(name: "ParentRoutingId", schema: "core", table: "CorrespondenceRoutings");
            migrationBuilder.DropColumn(name: "BatchGroupId", schema: "core", table: "CorrespondenceRoutings");
            migrationBuilder.DropColumn(name: "ReceivedByUserId", schema: "core", table: "CorrespondenceRoutings");
            migrationBuilder.DropColumn(name: "ActedOnBehalfOfUserId", schema: "core", table: "CorrespondenceRoutings");
            migrationBuilder.DropColumn(name: "ReceivedOnBehalfOfUserId", schema: "core", table: "CorrespondenceRoutings");
            migrationBuilder.DropColumn(name: "RepliedAtUtc", schema: "core", table: "CorrespondenceRoutings");
            migrationBuilder.DropColumn(name: "RepliedByUserId", schema: "core", table: "CorrespondenceRoutings");
            migrationBuilder.DropColumn(name: "RepliedOnBehalfOfUserId", schema: "core", table: "CorrespondenceRoutings");
            migrationBuilder.DropColumn(name: "ReplyText", schema: "core", table: "CorrespondenceRoutings");
            migrationBuilder.DropColumn(name: "ReturnReason", schema: "core", table: "CorrespondenceRoutings");
            migrationBuilder.DropColumn(name: "ArchivedCopyAtUtc", schema: "core", table: "CorrespondenceRoutings");
            migrationBuilder.DropColumn(name: "ArchivedCopyByUserId", schema: "core", table: "CorrespondenceRoutings");
            migrationBuilder.DropColumn(name: "ArchivedCopyOnBehalfOfUserId", schema: "core", table: "CorrespondenceRoutings");
        }
    }
}
