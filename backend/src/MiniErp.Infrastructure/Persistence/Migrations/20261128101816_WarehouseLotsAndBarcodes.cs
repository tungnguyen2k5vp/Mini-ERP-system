using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MiniErp.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WarehouseLotsAndBarcodes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "LotTracking",
                schema: "inventory",
                columns: table => new
                {
                    ProductId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EnabledAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LotTracking", x => x.ProductId);
                    table.ForeignKey(
                        name: "FK_LotTracking_Products_ProductId",
                        column: x => x.ProductId,
                        principalSchema: "catalog",
                        principalTable: "Products",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ProductBarcodes",
                schema: "catalog",
                columns: table => new
                {
                    Code = table.Column<string>(type: "varchar(80)", unicode: false, maxLength: 80, nullable: false, collation: "Latin1_General_100_BIN2"),
                    ProductId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UnitId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BaseUnitId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UnitKind = table.Column<byte>(type: "tinyint", nullable: false),
                    UnitFactor = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductBarcodes", x => x.Code);
                    table.CheckConstraint("CK_ProductBarcodes_Code", "DATALENGTH([Code]) BETWEEN 1 AND 80 AND DATALENGTH([Code]) = LEN([Code]) AND [Code] NOT LIKE '%[^!-~]%'");
                    table.CheckConstraint("CK_ProductBarcodes_Unit", "[UnitKind] = 2 AND [UnitFactor] > 0 AND [UnitFactor] <= 999999999999 AND ([BaseUnitId] <> [UnitId] OR [UnitFactor] = 1)");
                    table.ForeignKey(
                        name: "FK_ProductBarcodes_Lookups_UnitKind_BaseUnitId",
                        columns: x => new { x.UnitKind, x.BaseUnitId },
                        principalSchema: "catalog",
                        principalTable: "Lookups",
                        principalColumns: new[] { "Kind", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProductBarcodes_Lookups_UnitKind_UnitId",
                        columns: x => new { x.UnitKind, x.UnitId },
                        principalSchema: "catalog",
                        principalTable: "Lookups",
                        principalColumns: new[] { "Kind", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProductBarcodes_Products_ProductId",
                        column: x => x.ProductId,
                        principalSchema: "catalog",
                        principalTable: "Products",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "StockLotAllocations",
                schema: "inventory",
                columns: table => new
                {
                    DocumentId = table.Column<int>(type: "int", nullable: false),
                    ProductId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LotCode = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false, collation: "Latin1_General_100_BIN2"),
                    Quantity = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    ManufactureDate = table.Column<DateOnly>(type: "date", nullable: true),
                    ExpiryDate = table.Column<DateOnly>(type: "date", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StockLotAllocations", x => new { x.DocumentId, x.ProductId, x.LotCode });
                    table.CheckConstraint("CK_StockLotAllocations_Dates", "[ManufactureDate] IS NULL OR [ExpiryDate] IS NULL OR [ManufactureDate]<=[ExpiryDate]");
                    table.CheckConstraint("CK_StockLotAllocations_Quantity", "[Quantity] BETWEEN 0 AND 999999999999");
                    table.ForeignKey(
                        name: "FK_StockLotAllocations_DocumentLines_DocumentId_ProductId",
                        columns: x => new { x.DocumentId, x.ProductId },
                        principalSchema: "inventory",
                        principalTable: "DocumentLines",
                        principalColumns: new[] { "DocumentId", "ProductId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Lots",
                schema: "inventory",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProductId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Code = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false, collation: "Latin1_General_100_BIN2"),
                    ManufactureDate = table.Column<DateOnly>(type: "date", nullable: true),
                    ExpiryDate = table.Column<DateOnly>(type: "date", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Lots", x => x.Id);
                    table.UniqueConstraint("AK_Lots_ProductId_Id", x => new { x.ProductId, x.Id });
                    table.CheckConstraint("CK_Lots_Code", "DATALENGTH([Code]) BETWEEN 1 AND 64 AND [Code] COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^A-Z0-9._/-]%' AND DATALENGTH([Code])=LEN([Code])");
                    table.CheckConstraint("CK_Lots_Dates", "[ManufactureDate] IS NULL OR [ExpiryDate] IS NULL OR [ManufactureDate]<=[ExpiryDate]");
                    table.ForeignKey(
                        name: "FK_Lots_LotTracking_ProductId",
                        column: x => x.ProductId,
                        principalSchema: "inventory",
                        principalTable: "LotTracking",
                        principalColumn: "ProductId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LotBalances",
                schema: "inventory",
                columns: table => new
                {
                    WarehouseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProductId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LotId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OnHand = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LotBalances", x => new { x.WarehouseId, x.ProductId, x.LotId });
                    table.CheckConstraint("CK_LotBalances_Quantity", "[OnHand] BETWEEN 0 AND 999999999999");
                    table.ForeignKey(
                        name: "FK_LotBalances_Balances_WarehouseId_ProductId",
                        columns: x => new { x.WarehouseId, x.ProductId },
                        principalSchema: "inventory",
                        principalTable: "Balances",
                        principalColumns: new[] { "WarehouseId", "ProductId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LotBalances_Lots_ProductId_LotId",
                        columns: x => new { x.ProductId, x.LotId },
                        principalSchema: "inventory",
                        principalTable: "Lots",
                        principalColumns: new[] { "ProductId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LotMovements",
                schema: "inventory",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    DocumentId = table.Column<int>(type: "int", nullable: false),
                    WarehouseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProductId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LotId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    QuantityDelta = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    BalanceAfter = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    PostedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LotMovements", x => x.Id);
                    table.CheckConstraint("CK_LotMovements_Quantity", "[QuantityDelta]<>0 AND [QuantityDelta] BETWEEN -999999999999 AND 999999999999 AND [BalanceAfter] BETWEEN 0 AND 999999999999");
                    table.ForeignKey(
                        name: "FK_LotMovements_DocumentLines_DocumentId_ProductId",
                        columns: x => new { x.DocumentId, x.ProductId },
                        principalSchema: "inventory",
                        principalTable: "DocumentLines",
                        principalColumns: new[] { "DocumentId", "ProductId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LotMovements_LotBalances_WarehouseId_ProductId_LotId",
                        columns: x => new { x.WarehouseId, x.ProductId, x.LotId },
                        principalSchema: "inventory",
                        principalTable: "LotBalances",
                        principalColumns: new[] { "WarehouseId", "ProductId", "LotId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_LotBalances_ProductId_LotId",
                schema: "inventory",
                table: "LotBalances",
                columns: new[] { "ProductId", "LotId" });

            migrationBuilder.CreateIndex(
                name: "IX_LotMovements_DocumentId_ProductId",
                schema: "inventory",
                table: "LotMovements",
                columns: new[] { "DocumentId", "ProductId" });

            migrationBuilder.CreateIndex(
                name: "IX_LotMovements_DocumentId_WarehouseId_LotId",
                schema: "inventory",
                table: "LotMovements",
                columns: new[] { "DocumentId", "WarehouseId", "LotId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LotMovements_LotId_Id",
                schema: "inventory",
                table: "LotMovements",
                columns: new[] { "LotId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_LotMovements_WarehouseId_ProductId_Id",
                schema: "inventory",
                table: "LotMovements",
                columns: new[] { "WarehouseId", "ProductId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_LotMovements_WarehouseId_ProductId_LotId",
                schema: "inventory",
                table: "LotMovements",
                columns: new[] { "WarehouseId", "ProductId", "LotId" });

            migrationBuilder.CreateIndex(
                name: "IX_Lots_ProductId_Code",
                schema: "inventory",
                table: "Lots",
                columns: new[] { "ProductId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProductBarcodes_ProductId",
                schema: "catalog",
                table: "ProductBarcodes",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductBarcodes_UnitKind_BaseUnitId",
                schema: "catalog",
                table: "ProductBarcodes",
                columns: new[] { "UnitKind", "BaseUnitId" });

            migrationBuilder.CreateIndex(
                name: "IX_ProductBarcodes_UnitKind_UnitId",
                schema: "catalog",
                table: "ProductBarcodes",
                columns: new[] { "UnitKind", "UnitId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM inventory.LotTracking)
                    OR EXISTS (SELECT 1 FROM inventory.Lots)
                    OR EXISTS (SELECT 1 FROM inventory.StockLotAllocations)
                    OR EXISTS (SELECT 1 FROM inventory.LotMovements)
                    OR EXISTS (SELECT 1 FROM catalog.ProductBarcodes)
                    THROW 51000, 'Warehouse lot and barcode data must be preserved; restore a reviewed backup instead of downgrading.', 1;
                """);
            migrationBuilder.DropTable(
                name: "LotMovements",
                schema: "inventory");

            migrationBuilder.DropTable(
                name: "ProductBarcodes",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "StockLotAllocations",
                schema: "inventory");

            migrationBuilder.DropTable(
                name: "LotBalances",
                schema: "inventory");

            migrationBuilder.DropTable(
                name: "Lots",
                schema: "inventory");

            migrationBuilder.DropTable(
                name: "LotTracking",
                schema: "inventory");
        }
    }
}
