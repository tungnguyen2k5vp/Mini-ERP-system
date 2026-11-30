using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MiniErp.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InventoryPlanningAndUnits : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "BaseUnitId",
                schema: "orders",
                table: "QuotationLines",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "EnteredQuantity",
                schema: "orders",
                table: "QuotationLines",
                type: "decimal(19,4)",
                precision: 19,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "EnteredUnitPrice",
                schema: "orders",
                table: "QuotationLines",
                type: "decimal(19,4)",
                precision: 19,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "UnitFactor",
                schema: "orders",
                table: "PriceTiers",
                type: "decimal(19,4)",
                precision: 19,
                scale: 4,
                nullable: false,
                defaultValue: 1m);

            migrationBuilder.AddColumn<Guid>(
                name: "BaseUnitId",
                schema: "orders",
                table: "OrderLines",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "EnteredQuantity",
                schema: "orders",
                table: "OrderLines",
                type: "decimal(19,4)",
                precision: 19,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "EnteredUnitPrice",
                schema: "orders",
                table: "OrderLines",
                type: "decimal(19,4)",
                precision: 19,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SelectedUnitId",
                schema: "orders",
                table: "OrderLines",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "BaseUnitId",
                schema: "inventory",
                table: "DocumentLines",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "EnteredQuantity",
                schema: "inventory",
                table: "DocumentLines",
                type: "decimal(19,4)",
                precision: 19,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "EnteredUnitCost",
                schema: "inventory",
                table: "DocumentLines",
                type: "decimal(19,4)",
                precision: 19,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "UnitFactor",
                schema: "inventory",
                table: "DocumentLines",
                type: "decimal(19,4)",
                precision: 19,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "UnitId",
                schema: "inventory",
                table: "DocumentLines",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UnitName",
                schema: "inventory",
                table: "DocumentLines",
                type: "nvarchar(160)",
                maxLength: 160,
                nullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Before",
                schema: "audit",
                table: "AuditLogs",
                type: "nvarchar(max)",
                maxLength: 16000,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(4000)",
                oldMaxLength: 4000,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "After",
                schema: "audit",
                table: "AuditLogs",
                type: "nvarchar(max)",
                maxLength: 16000,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(4000)",
                oldMaxLength: 4000,
                oldNullable: true);

            migrationBuilder.CreateTable(
                name: "PlanningBatches",
                schema: "inventory",
                columns: table => new
                {
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ActorId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    PayloadHash = table.Column<string>(type: "char(64)", unicode: false, fixedLength: true, maxLength: 64, nullable: false),
                    UntilDate = table.Column<DateOnly>(type: "date", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlanningBatches", x => x.RequestId);
                });

            migrationBuilder.CreateTable(
                name: "Policies",
                schema: "inventory",
                columns: table => new
                {
                    WarehouseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProductId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    WarehouseKind = table.Column<byte>(type: "tinyint", nullable: false),
                    Minimum = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    Maximum = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    Safety = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    ReorderPoint = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    Target = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    LeadDays = table.Column<int>(type: "int", nullable: false),
                    MinimumOrderQuantity = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    PurchaseMultiple = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    SupplierKind = table.Column<byte>(type: "tinyint", nullable: false),
                    PreferredSupplierId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Policies", x => new { x.WarehouseId, x.ProductId });
                    table.CheckConstraint("CK_InventoryPolicies_Replenishment", "[LeadDays] BETWEEN 0 AND 365 AND [PurchaseMultiple]>0 AND [MinimumOrderQuantity]>0 AND [MinimumOrderQuantity] + (([PurchaseMultiple]-[MinimumOrderQuantity]%NULLIF([PurchaseMultiple],0))%NULLIF([PurchaseMultiple],0)) <= [Maximum]");
                    table.CheckConstraint("CK_InventoryPolicies_Thresholds", "[Minimum]>=0 AND [Minimum]<=[ReorderPoint] AND [Safety]>=0 AND [Safety]<=[ReorderPoint] AND [ReorderPoint]<=[Target] AND [Target]<=[Maximum] AND [Maximum]<=999999999999");
                    table.CheckConstraint("CK_InventoryPolicies_Types", "[WarehouseKind]=3 AND [SupplierKind]=2");
                    table.ForeignKey(
                        name: "FK_Policies_BusinessPartners_SupplierKind_PreferredSupplierId",
                        columns: x => new { x.SupplierKind, x.PreferredSupplierId },
                        principalSchema: "catalog",
                        principalTable: "BusinessPartners",
                        principalColumns: new[] { "Kind", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Policies_Lookups_WarehouseKind_WarehouseId",
                        columns: x => new { x.WarehouseKind, x.WarehouseId },
                        principalSchema: "catalog",
                        principalTable: "Lookups",
                        principalColumns: new[] { "Kind", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Policies_Products_ProductId",
                        column: x => x.ProductId,
                        principalSchema: "catalog",
                        principalTable: "Products",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ProductUnits",
                schema: "catalog",
                columns: table => new
                {
                    ProductId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UnitId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UnitKind = table.Column<byte>(type: "tinyint", nullable: false),
                    Factor = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductUnits", x => new { x.ProductId, x.UnitId });
                    table.CheckConstraint("CK_ProductUnits_Factor", "[Factor]>0 AND [Factor]<=999999999999 AND [UnitKind]=2");
                    table.ForeignKey(
                        name: "FK_ProductUnits_Lookups_UnitKind_UnitId",
                        columns: x => new { x.UnitKind, x.UnitId },
                        principalSchema: "catalog",
                        principalTable: "Lookups",
                        principalColumns: new[] { "Kind", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProductUnits_Products_ProductId",
                        column: x => x.ProductId,
                        principalSchema: "catalog",
                        principalTable: "Products",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PlanningBatchOrders",
                schema: "inventory",
                columns: table => new
                {
                    OrderId = table.Column<int>(type: "int", nullable: false),
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlanningBatchOrders", x => x.OrderId);
                    table.ForeignKey(
                        name: "FK_PlanningBatchOrders_Orders_OrderId",
                        column: x => x.OrderId,
                        principalSchema: "orders",
                        principalTable: "Orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PlanningBatchOrders_PlanningBatches_RequestId",
                        column: x => x.RequestId,
                        principalSchema: "inventory",
                        principalTable: "PlanningBatches",
                        principalColumn: "RequestId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PlanningBatchItems",
                schema: "inventory",
                columns: table => new
                {
                    OrderId = table.Column<int>(type: "int", nullable: false),
                    ProductId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    WarehouseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SupplierId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SupplierKind = table.Column<byte>(type: "tinyint", nullable: false),
                    Quantity = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    PolicyVersion = table.Column<byte[]>(type: "binary(8)", fixedLength: true, maxLength: 8, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlanningBatchItems", x => new { x.OrderId, x.ProductId });
                    table.CheckConstraint("CK_PlanningBatchItems_Values", "[Quantity]>0 AND [Quantity]<=999999999999 AND [SupplierKind]=2");
                    table.ForeignKey(
                        name: "FK_PlanningBatchItems_BusinessPartners_SupplierKind_SupplierId",
                        columns: x => new { x.SupplierKind, x.SupplierId },
                        principalSchema: "catalog",
                        principalTable: "BusinessPartners",
                        principalColumns: new[] { "Kind", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PlanningBatchItems_PlanningBatchOrders_OrderId",
                        column: x => x.OrderId,
                        principalSchema: "inventory",
                        principalTable: "PlanningBatchOrders",
                        principalColumn: "OrderId",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PlanningBatchItems_Policies_WarehouseId_ProductId",
                        columns: x => new { x.WarehouseId, x.ProductId },
                        principalSchema: "inventory",
                        principalTable: "Policies",
                        principalColumns: new[] { "WarehouseId", "ProductId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_QuotationLines_BaseUnitId",
                schema: "orders",
                table: "QuotationLines",
                column: "BaseUnitId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_QuotationLines_Units",
                schema: "orders",
                table: "QuotationLines",
                sql: "([EnteredQuantity] IS NULL AND [EnteredUnitPrice] IS NULL) OR ([BaseUnitId] IS NOT NULL AND [EnteredQuantity]>0 AND [EnteredUnitPrice]>=0 AND [Quantity]=[EnteredQuantity]*[UnitFactor])");

            migrationBuilder.CreateIndex(
                name: "IX_OrderLines_BaseUnitId",
                schema: "orders",
                table: "OrderLines",
                column: "BaseUnitId");

            migrationBuilder.CreateIndex(
                name: "IX_OrderLines_SelectedUnitId",
                schema: "orders",
                table: "OrderLines",
                column: "SelectedUnitId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_OrderLines_Units",
                schema: "orders",
                table: "OrderLines",
                sql: "([EnteredQuantity] IS NULL AND [EnteredUnitPrice] IS NULL) OR ([SelectedUnitId] IS NOT NULL AND [BaseUnitId] IS NOT NULL AND [UnitFactor]>0 AND [EnteredQuantity]>0 AND [EnteredUnitPrice]>=0 AND [Quantity]=[EnteredQuantity]*[UnitFactor])");

            migrationBuilder.CreateIndex(
                name: "IX_DocumentLines_BaseUnitId",
                schema: "inventory",
                table: "DocumentLines",
                column: "BaseUnitId");

            migrationBuilder.CreateIndex(
                name: "IX_DocumentLines_UnitId",
                schema: "inventory",
                table: "DocumentLines",
                column: "UnitId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_StockLines_Units",
                schema: "inventory",
                table: "DocumentLines",
                sql: "[UnitId] IS NULL OR ([UnitFactor]>0 AND [EnteredQuantity] IS NOT NULL AND [Quantity]=[EnteredQuantity]*[UnitFactor])");

            migrationBuilder.CreateIndex(
                name: "IX_PlanningBatchItems_SupplierKind_SupplierId",
                schema: "inventory",
                table: "PlanningBatchItems",
                columns: new[] { "SupplierKind", "SupplierId" });

            migrationBuilder.CreateIndex(
                name: "IX_PlanningBatchItems_WarehouseId_ProductId",
                schema: "inventory",
                table: "PlanningBatchItems",
                columns: new[] { "WarehouseId", "ProductId" });

            migrationBuilder.CreateIndex(
                name: "IX_PlanningBatchOrders_RequestId",
                schema: "inventory",
                table: "PlanningBatchOrders",
                column: "RequestId");

            migrationBuilder.CreateIndex(
                name: "IX_Policies_ProductId",
                schema: "inventory",
                table: "Policies",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_Policies_SupplierKind_PreferredSupplierId",
                schema: "inventory",
                table: "Policies",
                columns: new[] { "SupplierKind", "PreferredSupplierId" });

            migrationBuilder.CreateIndex(
                name: "IX_Policies_WarehouseKind_WarehouseId",
                schema: "inventory",
                table: "Policies",
                columns: new[] { "WarehouseKind", "WarehouseId" });

            migrationBuilder.CreateIndex(
                name: "IX_ProductUnits_UnitKind_UnitId",
                schema: "catalog",
                table: "ProductUnits",
                columns: new[] { "UnitKind", "UnitId" });

            migrationBuilder.AddForeignKey(
                name: "FK_DocumentLines_Lookups_BaseUnitId",
                schema: "inventory",
                table: "DocumentLines",
                column: "BaseUnitId",
                principalSchema: "catalog",
                principalTable: "Lookups",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_DocumentLines_Lookups_UnitId",
                schema: "inventory",
                table: "DocumentLines",
                column: "UnitId",
                principalSchema: "catalog",
                principalTable: "Lookups",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_OrderLines_Lookups_BaseUnitId",
                schema: "orders",
                table: "OrderLines",
                column: "BaseUnitId",
                principalSchema: "catalog",
                principalTable: "Lookups",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_OrderLines_Lookups_SelectedUnitId",
                schema: "orders",
                table: "OrderLines",
                column: "SelectedUnitId",
                principalSchema: "catalog",
                principalTable: "Lookups",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_QuotationLines_Lookups_BaseUnitId",
                schema: "orders",
                table: "QuotationLines",
                column: "BaseUnitId",
                principalSchema: "catalog",
                principalTable: "Lookups",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF EXISTS(SELECT 1 FROM inventory.Policies) OR EXISTS(SELECT 1 FROM inventory.PlanningBatches)
                    OR EXISTS(SELECT 1 FROM catalog.ProductUnits)
                    OR EXISTS(SELECT 1 FROM orders.OrderLines WHERE EnteredQuantity IS NOT NULL)
                    OR EXISTS(SELECT 1 FROM orders.QuotationLines WHERE EnteredQuantity IS NOT NULL)
                    OR EXISTS(SELECT 1 FROM inventory.DocumentLines WHERE UnitId IS NOT NULL)
                    OR EXISTS(SELECT 1 FROM audit.AuditLogs WHERE LEN([Before])>4000 OR LEN([After])>4000)
                    THROW 51004,'Planning or unit history exists. Preserve it before any schema downgrade.',1;
                """);
            migrationBuilder.DropForeignKey(
                name: "FK_DocumentLines_Lookups_BaseUnitId",
                schema: "inventory",
                table: "DocumentLines");

            migrationBuilder.DropForeignKey(
                name: "FK_DocumentLines_Lookups_UnitId",
                schema: "inventory",
                table: "DocumentLines");

            migrationBuilder.DropForeignKey(
                name: "FK_OrderLines_Lookups_BaseUnitId",
                schema: "orders",
                table: "OrderLines");

            migrationBuilder.DropForeignKey(
                name: "FK_OrderLines_Lookups_SelectedUnitId",
                schema: "orders",
                table: "OrderLines");

            migrationBuilder.DropForeignKey(
                name: "FK_QuotationLines_Lookups_BaseUnitId",
                schema: "orders",
                table: "QuotationLines");

            migrationBuilder.DropTable(
                name: "PlanningBatchItems",
                schema: "inventory");

            migrationBuilder.DropTable(
                name: "ProductUnits",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "PlanningBatchOrders",
                schema: "inventory");

            migrationBuilder.DropTable(
                name: "Policies",
                schema: "inventory");

            migrationBuilder.DropTable(
                name: "PlanningBatches",
                schema: "inventory");

            migrationBuilder.DropIndex(
                name: "IX_QuotationLines_BaseUnitId",
                schema: "orders",
                table: "QuotationLines");

            migrationBuilder.DropCheckConstraint(
                name: "CK_QuotationLines_Units",
                schema: "orders",
                table: "QuotationLines");

            migrationBuilder.DropIndex(
                name: "IX_OrderLines_BaseUnitId",
                schema: "orders",
                table: "OrderLines");

            migrationBuilder.DropIndex(
                name: "IX_OrderLines_SelectedUnitId",
                schema: "orders",
                table: "OrderLines");

            migrationBuilder.DropCheckConstraint(
                name: "CK_OrderLines_Units",
                schema: "orders",
                table: "OrderLines");

            migrationBuilder.DropIndex(
                name: "IX_DocumentLines_BaseUnitId",
                schema: "inventory",
                table: "DocumentLines");

            migrationBuilder.DropIndex(
                name: "IX_DocumentLines_UnitId",
                schema: "inventory",
                table: "DocumentLines");

            migrationBuilder.DropCheckConstraint(
                name: "CK_StockLines_Units",
                schema: "inventory",
                table: "DocumentLines");

            migrationBuilder.DropColumn(
                name: "BaseUnitId",
                schema: "orders",
                table: "QuotationLines");

            migrationBuilder.DropColumn(
                name: "EnteredQuantity",
                schema: "orders",
                table: "QuotationLines");

            migrationBuilder.DropColumn(
                name: "EnteredUnitPrice",
                schema: "orders",
                table: "QuotationLines");

            migrationBuilder.DropColumn(
                name: "UnitFactor",
                schema: "orders",
                table: "PriceTiers");

            migrationBuilder.DropColumn(
                name: "BaseUnitId",
                schema: "orders",
                table: "OrderLines");

            migrationBuilder.DropColumn(
                name: "EnteredQuantity",
                schema: "orders",
                table: "OrderLines");

            migrationBuilder.DropColumn(
                name: "EnteredUnitPrice",
                schema: "orders",
                table: "OrderLines");

            migrationBuilder.DropColumn(
                name: "SelectedUnitId",
                schema: "orders",
                table: "OrderLines");

            migrationBuilder.DropColumn(
                name: "BaseUnitId",
                schema: "inventory",
                table: "DocumentLines");

            migrationBuilder.DropColumn(
                name: "EnteredQuantity",
                schema: "inventory",
                table: "DocumentLines");

            migrationBuilder.DropColumn(
                name: "EnteredUnitCost",
                schema: "inventory",
                table: "DocumentLines");

            migrationBuilder.DropColumn(
                name: "UnitFactor",
                schema: "inventory",
                table: "DocumentLines");

            migrationBuilder.DropColumn(
                name: "UnitId",
                schema: "inventory",
                table: "DocumentLines");

            migrationBuilder.DropColumn(
                name: "UnitName",
                schema: "inventory",
                table: "DocumentLines");

            migrationBuilder.AlterColumn<string>(
                name: "Before",
                schema: "audit",
                table: "AuditLogs",
                type: "nvarchar(4000)",
                maxLength: 4000,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(max)",
                oldMaxLength: 16000,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "After",
                schema: "audit",
                table: "AuditLogs",
                type: "nvarchar(4000)",
                maxLength: 4000,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(max)",
                oldMaxLength: 16000,
                oldNullable: true);
        }
    }
}
