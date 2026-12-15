using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MiniErp.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MesProductionQuality : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "mes");

            migrationBuilder.CreateTable(
                name: "ProductionOrders",
                schema: "mes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PayloadHash = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false, collation: "Latin1_General_100_BIN2"),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProductId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Sku = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    ProductName = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                    UnitName = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                    PlannedQuantity = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<byte>(type: "tinyint", nullable: false),
                    Note = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    CancellationReason = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ReleasedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    CompletedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    CancelledAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductionOrders", x => x.Id);
                    table.CheckConstraint("CK_MesOrders_PayloadHash", "LEN([PayloadHash])=64 AND [PayloadHash] NOT LIKE '%[^0-9A-F]%'");
                    table.CheckConstraint("CK_MesOrders_Quantity", "[PlannedQuantity] BETWEEN 1 AND 1000");
                    table.CheckConstraint("CK_MesOrders_State", "([Status]=1 AND [ReleasedAtUtc] IS NULL AND [CompletedAtUtc] IS NULL AND [CancelledAtUtc] IS NULL AND [CancellationReason] IS NULL)\nOR ([Status]=2 AND [ReleasedAtUtc] IS NOT NULL AND [CompletedAtUtc] IS NULL AND [CancelledAtUtc] IS NULL AND [CancellationReason] IS NULL)\nOR ([Status]=3 AND [ReleasedAtUtc] IS NOT NULL AND [CompletedAtUtc] IS NOT NULL AND [CancelledAtUtc] IS NULL AND [CancellationReason] IS NULL)\nOR ([Status]=4 AND [CompletedAtUtc] IS NULL AND [CancelledAtUtc] IS NOT NULL AND [CancellationReason] IS NOT NULL AND LEN([CancellationReason])>0)");
                    table.CheckConstraint("CK_MesOrders_Time", "DATEPART(TZOFFSET,[CreatedAtUtc])=0\nAND ([ReleasedAtUtc] IS NULL OR (DATEPART(TZOFFSET,[ReleasedAtUtc])=0 AND [ReleasedAtUtc]>=[CreatedAtUtc]))\nAND ([CompletedAtUtc] IS NULL OR (DATEPART(TZOFFSET,[CompletedAtUtc])=0 AND [CompletedAtUtc]>=[ReleasedAtUtc]))\nAND ([CancelledAtUtc] IS NULL OR (DATEPART(TZOFFSET,[CancelledAtUtc])=0 AND [CancelledAtUtc]>=COALESCE([ReleasedAtUtc],[CreatedAtUtc])))");
                    table.ForeignKey(
                        name: "FK_ProductionOrders_Products_ProductId",
                        column: x => x.ProductId,
                        principalSchema: "catalog",
                        principalTable: "Products",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProductionOrders_Users_CreatedBy",
                        column: x => x.CreatedBy,
                        principalSchema: "auth",
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Serials",
                schema: "mes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrderId = table.Column<int>(type: "int", nullable: false),
                    Code = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false, collation: "Latin1_General_100_BIN2"),
                    Stage = table.Column<byte>(type: "tinyint", nullable: false),
                    StageAttempts = table.Column<int>(type: "int", nullable: false),
                    Sequence = table.Column<int>(type: "int", nullable: false),
                    LastOutcome = table.Column<byte>(type: "tinyint", nullable: true),
                    LastOccurredAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LastRecordedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Serials", x => x.Id);
                    table.UniqueConstraint("AK_Serials_Id_OrderId", x => new { x.Id, x.OrderId });
                    table.CheckConstraint("CK_MesSerials_Code", "LEN([Code]) BETWEEN 1 AND 64 AND DATALENGTH([Code])=LEN([Code]) AND [Code] NOT LIKE '%[^A-Z0-9_./-]%'");
                    table.CheckConstraint("CK_MesSerials_State", "[Stage] BETWEEN 1 AND 4 AND [StageAttempts] BETWEEN 0 AND 100\nAND [Sequence] BETWEEN [Stage]-1+[StageAttempts] AND ([Stage]-1)*100+[StageAttempts]\nAND (([Sequence]=0 AND [LastOutcome] IS NULL AND [LastOccurredAtUtc] IS NULL AND [LastRecordedAtUtc] IS NULL)\n  OR ([Sequence]>0 AND [LastOutcome] IS NOT NULL AND [LastOccurredAtUtc] IS NOT NULL AND [LastRecordedAtUtc] IS NOT NULL\n    AND DATEPART(TZOFFSET,[LastOccurredAtUtc])=0 AND DATEPART(TZOFFSET,[LastRecordedAtUtc])=0\n    AND (([LastOutcome]=1 AND [Stage]>1 AND [StageAttempts]=0) OR ([LastOutcome]=2 AND [Stage]<4 AND [StageAttempts]>0))))");
                    table.ForeignKey(
                        name: "FK_Serials_ProductionOrders_OrderId",
                        column: x => x.OrderId,
                        principalSchema: "mes",
                        principalTable: "ProductionOrders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Events",
                schema: "mes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrderId = table.Column<int>(type: "int", nullable: false),
                    SerialId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Stage = table.Column<byte>(type: "tinyint", nullable: false),
                    Outcome = table.Column<byte>(type: "tinyint", nullable: false),
                    Attempt = table.Column<int>(type: "int", nullable: false),
                    Sequence = table.Column<int>(type: "int", nullable: false),
                    StationCode = table.Column<string>(type: "varchar(13)", unicode: false, maxLength: 13, nullable: false, collation: "Latin1_General_100_BIN2"),
                    PayloadHash = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false, collation: "Latin1_General_100_BIN2"),
                    ActorId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OccurredAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RecordedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Note = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    Ingress = table.Column<string>(type: "varchar(3)", unicode: false, maxLength: 3, nullable: false, collation: "Latin1_General_100_BIN2")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Events", x => x.Id);
                    table.CheckConstraint("CK_MesEvents_Payload", "[Ingress] IN ('api','csv') AND DATALENGTH([Ingress])=3 AND LEN([PayloadHash])=64 AND [PayloadHash] NOT LIKE '%[^0-9A-F]%'");
                    table.CheckConstraint("CK_MesEvents_Position", "[Outcome] IN (1,2) AND [Attempt] BETWEEN 1 AND 100\nAND [Sequence] BETWEEN [Stage]-1+[Attempt] AND ([Stage]-1)*100+[Attempt]");
                    table.CheckConstraint("CK_MesEvents_Station", "DATALENGTH([StationCode])=LEN([StationCode])\nAND (([Stage]=1 AND [StationCode]='ASSEMBLY-01') OR ([Stage]=2 AND [StationCode]='INSPECTION-01')\n  OR ([Stage]=3 AND [StationCode]='PACKAGING-01'))");
                    table.CheckConstraint("CK_MesEvents_Time", "DATEPART(TZOFFSET,[OccurredAtUtc])=0 AND DATEPART(TZOFFSET,[RecordedAtUtc])=0");
                    table.ForeignKey(
                        name: "FK_Events_Serials_SerialId_OrderId",
                        columns: x => new { x.SerialId, x.OrderId },
                        principalSchema: "mes",
                        principalTable: "Serials",
                        principalColumns: new[] { "Id", "OrderId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Events_Users_ActorId",
                        column: x => x.ActorId,
                        principalSchema: "auth",
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Events_ActorId",
                schema: "mes",
                table: "Events",
                column: "ActorId");

            migrationBuilder.CreateIndex(
                name: "IX_Events_RecordedAtUtc_Id",
                schema: "mes",
                table: "Events",
                columns: new[] { "RecordedAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_Events_SerialId_OrderId",
                schema: "mes",
                table: "Events",
                columns: new[] { "SerialId", "OrderId" });

            migrationBuilder.CreateIndex(
                name: "IX_Events_SerialId_Sequence",
                schema: "mes",
                table: "Events",
                columns: new[] { "SerialId", "Sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Events_SerialId_Stage_Attempt",
                schema: "mes",
                table: "Events",
                columns: new[] { "SerialId", "Stage", "Attempt" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProductionOrders_CreatedBy",
                schema: "mes",
                table: "ProductionOrders",
                column: "CreatedBy");

            migrationBuilder.CreateIndex(
                name: "IX_ProductionOrders_ProductId",
                schema: "mes",
                table: "ProductionOrders",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductionOrders_RequestId",
                schema: "mes",
                table: "ProductionOrders",
                column: "RequestId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProductionOrders_Status_Id",
                schema: "mes",
                table: "ProductionOrders",
                columns: new[] { "Status", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_Serials_Code",
                schema: "mes",
                table: "Serials",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Serials_OrderId_Code",
                schema: "mes",
                table: "Serials",
                columns: new[] { "OrderId", "Code" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM mes.ProductionOrders) OR EXISTS (SELECT 1 FROM mes.Serials) OR EXISTS (SELECT 1 FROM mes.Events)
                    THROW 51000, 'MES orders, serials and station history must be preserved; restore a reviewed backup instead of downgrading.', 1;
                """);
            migrationBuilder.DropTable(
                name: "Events",
                schema: "mes");

            migrationBuilder.DropTable(
                name: "Serials",
                schema: "mes");

            migrationBuilder.DropTable(
                name: "ProductionOrders",
                schema: "mes");
        }
    }
}
