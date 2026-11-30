using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MiniErp.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PriceLists : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PriceListCode",
                schema: "orders",
                table: "QuotationLines",
                type: "varchar(32)",
                unicode: false,
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "PriceListId",
                schema: "orders",
                table: "QuotationLines",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PriceSource",
                schema: "orders",
                table: "QuotationLines",
                type: "nvarchar(160)",
                maxLength: 160,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PriceListCode",
                schema: "orders",
                table: "OrderLines",
                type: "varchar(32)",
                unicode: false,
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "PriceListId",
                schema: "orders",
                table: "OrderLines",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PriceSource",
                schema: "orders",
                table: "OrderLines",
                type: "nvarchar(160)",
                maxLength: 160,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ReferencePrice",
                schema: "orders",
                table: "OrderLines",
                type: "decimal(19,4)",
                precision: 19,
                scale: 4,
                nullable: true);

            migrationBuilder.AddUniqueConstraint(
                name: "AK_BusinessPartners_Kind_Id",
                schema: "catalog",
                table: "BusinessPartners",
                columns: new[] { "Kind", "Id" });

            migrationBuilder.CreateTable(
                name: "CustomerGroups",
                schema: "orders",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatePayloadHash = table.Column<string>(type: "char(64)", unicode: false, fixedLength: true, maxLength: 64, nullable: false),
                    Code = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomerGroups", x => x.Id);
                    table.CheckConstraint("CK_CustomerGroups_Code", "[Code] COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^A-Z0-9._-]%' AND LEN([Code]) BETWEEN 2 AND 32 AND DATALENGTH([Code]) = LEN([Code])");
                    table.ForeignKey(
                        name: "FK_CustomerGroups_Users_CreatedBy",
                        column: x => x.CreatedBy,
                        principalSchema: "auth",
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CustomerGroupMembers",
                schema: "orders",
                columns: table => new
                {
                    CustomerGroupId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CustomerId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CustomerKind = table.Column<byte>(type: "tinyint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomerGroupMembers", x => new { x.CustomerGroupId, x.CustomerId });
                    table.CheckConstraint("CK_CustomerGroupMembers_Customer", "[CustomerKind] = 1");
                    table.ForeignKey(
                        name: "FK_CustomerGroupMembers_BusinessPartners_CustomerKind_CustomerId",
                        columns: x => new { x.CustomerKind, x.CustomerId },
                        principalSchema: "catalog",
                        principalTable: "BusinessPartners",
                        principalColumns: new[] { "Kind", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CustomerGroupMembers_CustomerGroups_CustomerGroupId",
                        column: x => x.CustomerGroupId,
                        principalSchema: "orders",
                        principalTable: "CustomerGroups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PriceLists",
                schema: "orders",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatePayloadHash = table.Column<string>(type: "char(64)", unicode: false, fixedLength: true, maxLength: 64, nullable: false),
                    Code = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    ValidFrom = table.Column<DateOnly>(type: "date", nullable: false),
                    ValidUntil = table.Column<DateOnly>(type: "date", nullable: true),
                    Priority = table.Column<int>(type: "int", nullable: false),
                    CustomerKind = table.Column<byte>(type: "tinyint", nullable: false),
                    CustomerId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CustomerGroupId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PriceLists", x => x.Id);
                    table.CheckConstraint("CK_PriceLists_Code", "[Code] COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^A-Z0-9._-]%' AND LEN([Code]) BETWEEN 2 AND 32 AND DATALENGTH([Code]) = LEN([Code])");
                    table.CheckConstraint("CK_PriceLists_Dates", "[ValidUntil] IS NULL OR [ValidUntil] >= [ValidFrom]");
                    table.CheckConstraint("CK_PriceLists_Priority", "[Priority] BETWEEN 0 AND 1000");
                    table.CheckConstraint("CK_PriceLists_Target", "[CustomerKind] = 1 AND ([CustomerId] IS NULL OR [CustomerGroupId] IS NULL)");
                    table.ForeignKey(
                        name: "FK_PriceLists_BusinessPartners_CustomerKind_CustomerId",
                        columns: x => new { x.CustomerKind, x.CustomerId },
                        principalSchema: "catalog",
                        principalTable: "BusinessPartners",
                        principalColumns: new[] { "Kind", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PriceLists_CustomerGroups_CustomerGroupId",
                        column: x => x.CustomerGroupId,
                        principalSchema: "orders",
                        principalTable: "CustomerGroups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PriceLists_Users_CreatedBy",
                        column: x => x.CreatedBy,
                        principalSchema: "auth",
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PriceTiers",
                schema: "orders",
                columns: table => new
                {
                    PriceListId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProductId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UnitId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MinimumQuantity = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    UnitKind = table.Column<byte>(type: "tinyint", nullable: false),
                    UnitPrice = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PriceTiers", x => new { x.PriceListId, x.ProductId, x.UnitId, x.MinimumQuantity });
                    table.CheckConstraint("CK_PriceTiers_Values", "[UnitKind] = 2 AND [MinimumQuantity] > 0 AND [MinimumQuantity] <= 999999999999 AND [UnitPrice] BETWEEN 0 AND 999999999999");
                    table.ForeignKey(
                        name: "FK_PriceTiers_Lookups_UnitKind_UnitId",
                        columns: x => new { x.UnitKind, x.UnitId },
                        principalSchema: "catalog",
                        principalTable: "Lookups",
                        principalColumns: new[] { "Kind", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PriceTiers_PriceLists_PriceListId",
                        column: x => x.PriceListId,
                        principalSchema: "orders",
                        principalTable: "PriceLists",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PriceTiers_Products_ProductId",
                        column: x => x.ProductId,
                        principalSchema: "catalog",
                        principalTable: "Products",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_QuotationLines_PriceListId",
                schema: "orders",
                table: "QuotationLines",
                column: "PriceListId");

            migrationBuilder.CreateIndex(
                name: "IX_OrderLines_PriceListId",
                schema: "orders",
                table: "OrderLines",
                column: "PriceListId");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerGroupMembers_CustomerKind_CustomerId",
                schema: "orders",
                table: "CustomerGroupMembers",
                columns: new[] { "CustomerKind", "CustomerId" });

            migrationBuilder.CreateIndex(
                name: "IX_CustomerGroups_Code",
                schema: "orders",
                table: "CustomerGroups",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CustomerGroups_CreatedBy",
                schema: "orders",
                table: "CustomerGroups",
                column: "CreatedBy");

            migrationBuilder.CreateIndex(
                name: "IX_PriceLists_Code",
                schema: "orders",
                table: "PriceLists",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PriceLists_CreatedBy",
                schema: "orders",
                table: "PriceLists",
                column: "CreatedBy");

            migrationBuilder.CreateIndex(
                name: "IX_PriceLists_CustomerGroupId",
                schema: "orders",
                table: "PriceLists",
                column: "CustomerGroupId");

            migrationBuilder.CreateIndex(
                name: "IX_PriceLists_CustomerKind_CustomerId",
                schema: "orders",
                table: "PriceLists",
                columns: new[] { "CustomerKind", "CustomerId" });

            migrationBuilder.CreateIndex(
                name: "IX_PriceTiers_ProductId_UnitId_MinimumQuantity",
                schema: "orders",
                table: "PriceTiers",
                columns: new[] { "ProductId", "UnitId", "MinimumQuantity" });

            migrationBuilder.CreateIndex(
                name: "IX_PriceTiers_UnitKind_UnitId",
                schema: "orders",
                table: "PriceTiers",
                columns: new[] { "UnitKind", "UnitId" });

            migrationBuilder.AddForeignKey(
                name: "FK_OrderLines_PriceLists_PriceListId",
                schema: "orders",
                table: "OrderLines",
                column: "PriceListId",
                principalSchema: "orders",
                principalTable: "PriceLists",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_QuotationLines_PriceLists_PriceListId",
                schema: "orders",
                table: "QuotationLines",
                column: "PriceListId",
                principalSchema: "orders",
                principalTable: "PriceLists",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM orders.PriceLists) OR EXISTS (SELECT 1 FROM orders.CustomerGroups)
                   OR EXISTS (SELECT 1 FROM orders.QuotationLines WHERE PriceSource IS NOT NULL OR PriceListId IS NOT NULL)
                   OR EXISTS (SELECT 1 FROM orders.OrderLines WHERE ReferencePrice IS NOT NULL)
                    THROW 51003, 'Price-list history exists. Preserve it before any schema downgrade.', 1;
                """);
            migrationBuilder.DropForeignKey(
                name: "FK_OrderLines_PriceLists_PriceListId",
                schema: "orders",
                table: "OrderLines");

            migrationBuilder.DropForeignKey(
                name: "FK_QuotationLines_PriceLists_PriceListId",
                schema: "orders",
                table: "QuotationLines");

            migrationBuilder.DropTable(
                name: "CustomerGroupMembers",
                schema: "orders");

            migrationBuilder.DropTable(
                name: "PriceTiers",
                schema: "orders");

            migrationBuilder.DropTable(
                name: "PriceLists",
                schema: "orders");

            migrationBuilder.DropTable(
                name: "CustomerGroups",
                schema: "orders");

            migrationBuilder.DropIndex(
                name: "IX_QuotationLines_PriceListId",
                schema: "orders",
                table: "QuotationLines");

            migrationBuilder.DropIndex(
                name: "IX_OrderLines_PriceListId",
                schema: "orders",
                table: "OrderLines");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_BusinessPartners_Kind_Id",
                schema: "catalog",
                table: "BusinessPartners");

            migrationBuilder.DropColumn(
                name: "PriceListCode",
                schema: "orders",
                table: "QuotationLines");

            migrationBuilder.DropColumn(
                name: "PriceListId",
                schema: "orders",
                table: "QuotationLines");

            migrationBuilder.DropColumn(
                name: "PriceSource",
                schema: "orders",
                table: "QuotationLines");

            migrationBuilder.DropColumn(
                name: "PriceListCode",
                schema: "orders",
                table: "OrderLines");

            migrationBuilder.DropColumn(
                name: "PriceListId",
                schema: "orders",
                table: "OrderLines");

            migrationBuilder.DropColumn(
                name: "PriceSource",
                schema: "orders",
                table: "OrderLines");

            migrationBuilder.DropColumn(
                name: "ReferencePrice",
                schema: "orders",
                table: "OrderLines");
        }
    }
}
