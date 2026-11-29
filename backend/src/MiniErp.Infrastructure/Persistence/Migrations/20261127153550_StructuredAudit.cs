using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MiniErp.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class StructuredAudit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "Before",
                schema: "audit",
                table: "AuditLogs",
                type: "nvarchar(4000)",
                maxLength: 4000,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(1000)",
                oldMaxLength: 1000,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "After",
                schema: "audit",
                table: "AuditLogs",
                type: "nvarchar(4000)",
                maxLength: 4000,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(1000)",
                oldMaxLength: 1000,
                oldNullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ChangedFields",
                schema: "audit",
                table: "AuditLogs",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RequestId",
                schema: "audit",
                table: "AuditLogs",
                type: "nvarchar(128)",
                maxLength: 128,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Roll back the application while retaining this additive schema once new audit data exists.
            migrationBuilder.Sql("IF EXISTS (SELECT 1 FROM audit.AuditLogs WHERE ChangedFields IS NOT NULL OR RequestId IS NOT NULL OR DATALENGTH([Before])>2000 OR DATALENGTH([After])>2000) THROW 51000, 'Preserve structured audit history; roll back application code without downgrading this migration.', 1;");
            migrationBuilder.DropColumn(
                name: "ChangedFields",
                schema: "audit",
                table: "AuditLogs");

            migrationBuilder.DropColumn(
                name: "RequestId",
                schema: "audit",
                table: "AuditLogs");

            migrationBuilder.AlterColumn<string>(
                name: "Before",
                schema: "audit",
                table: "AuditLogs",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(4000)",
                oldMaxLength: 4000,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "After",
                schema: "audit",
                table: "AuditLogs",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(4000)",
                oldMaxLength: 4000,
                oldNullable: true);
        }
    }
}
