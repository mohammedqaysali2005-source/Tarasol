using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tarasol.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Phase04ForensicDlpWatermark : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ForensicTraceCode",
                schema: "iam",
                table: "Users",
                type: "nvarchar(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "");

            migrationBuilder.Sql("""
                UPDATE iam.Users
                SET ForensicTraceCode = N'TR-'
                    + TRANSLATE(UPPER(LEFT(REPLACE(CONVERT(NVARCHAR(36), Id), N'-', N''), 4)), N'01OIL', N'789AB')
                    + N'-'
                    + TRANSLATE(UPPER(RIGHT(REPLACE(CONVERT(NVARCHAR(36), NEWID()), N'-', N''), 1)), N'01OIL', N'23456')
                WHERE ForensicTraceCode = N'' OR ForensicTraceCode IS NULL;
                """);

            migrationBuilder.CreateTable(
                name: "AttachmentAccessLogs",
                schema: "audit",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWSEQUENTIALID()"),
                    OccurredAtUtc = table.Column<DateTime>(type: "datetime2(7)", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Username = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    ForensicTraceCode = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    AttachmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CorrespondenceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ActionType = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    TraceEventCode = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    DeliveredSha256 = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    OriginalSha256 = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    MachineName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    IpAddress = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AttachmentAccessLogs", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Users_ForensicTraceCode",
                schema: "iam",
                table: "Users",
                column: "ForensicTraceCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AttachmentAccessLogs_AttachmentId",
                schema: "audit",
                table: "AttachmentAccessLogs",
                column: "AttachmentId");

            migrationBuilder.CreateIndex(
                name: "IX_AttachmentAccessLogs_DeliveredSha256",
                schema: "audit",
                table: "AttachmentAccessLogs",
                column: "DeliveredSha256");

            migrationBuilder.CreateIndex(
                name: "IX_AttachmentAccessLogs_ForensicTraceCode",
                schema: "audit",
                table: "AttachmentAccessLogs",
                column: "ForensicTraceCode");

            migrationBuilder.CreateIndex(
                name: "IX_AttachmentAccessLogs_OccurredAtUtc",
                schema: "audit",
                table: "AttachmentAccessLogs",
                column: "OccurredAtUtc",
                descending: new bool[0]);

            migrationBuilder.CreateIndex(
                name: "IX_AttachmentAccessLogs_TraceEventCode",
                schema: "audit",
                table: "AttachmentAccessLogs",
                column: "TraceEventCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AttachmentAccessLogs_UserId",
                schema: "audit",
                table: "AttachmentAccessLogs",
                column: "UserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AttachmentAccessLogs",
                schema: "audit");

            migrationBuilder.DropIndex(
                name: "IX_Users_ForensicTraceCode",
                schema: "iam",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "ForensicTraceCode",
                schema: "iam",
                table: "Users");
        }
    }
}
