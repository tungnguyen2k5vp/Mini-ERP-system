using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MiniErp.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class QuotationPricing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Integer ticks/cents avoid SQL decimal division rounding before the final cent decision.
            migrationBuilder.Sql("""
                CREATE OR ALTER FUNCTION orders.PriceAtQuantity(@Net decimal(19,2), @Ordered decimal(19,4), @Quantity decimal(19,4))
                RETURNS decimal(19,2) WITH SCHEMABINDING AS
                BEGIN
                    IF @Net IS NULL OR @Net<0 OR @Ordered<=0 OR @Quantity<0 OR @Quantity>@Ordered RETURN NULL;
                    DECLARE @N decimal(38,0)=CAST(@Net*100 AS decimal(16,0))*CAST(@Quantity*10000 AS decimal(20,0));
                    DECLARE @D decimal(20,0)=CAST(@Ordered*10000 AS decimal(20,0));
                    DECLARE @R decimal(20,0)=@N%@D;
                    DECLARE @C decimal(16,0)=CAST((@N-@R)/@D AS decimal(16,0))+CASE WHEN @R*2>=@D THEN 1 ELSE 0 END;
                    RETURN @C/100;
                END
                """);
            migrationBuilder.AddColumn<string>(
                name: "DeliveryAddress",
                schema: "orders",
                table: "Orders",
                type: "nvarchar(250)",
                maxLength: 250,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PaymentTermsDays",
                schema: "orders",
                table: "Orders",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SourceQuotationId",
                schema: "orders",
                table: "Orders",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "DocumentDiscount",
                schema: "orders",
                table: "OrderLines",
                type: "decimal(19,2)",
                precision: 19,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "LineDiscount",
                schema: "orders",
                table: "OrderLines",
                type: "decimal(19,2)",
                precision: 19,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "NetAmount",
                schema: "orders",
                table: "OrderLines",
                type: "decimal(19,2)",
                precision: 19,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "UnitFactor",
                schema: "orders",
                table: "OrderLines",
                type: "decimal(19,4)",
                precision: 19,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UnitName",
                schema: "orders",
                table: "OrderLines",
                type: "nvarchar(160)",
                maxLength: 160,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Quotations",
                schema: "orders",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatePayloadHash = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    CustomerId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    WarehouseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    WarehouseKind = table.Column<byte>(type: "tinyint", nullable: false),
                    ResponsibleUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ResponsibleName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    MakerId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IssueDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ValidUntil = table.Column<DateOnly>(type: "date", nullable: false),
                    DeliveryAddress = table.Column<string>(type: "nvarchar(250)", maxLength: 250, nullable: true),
                    PaymentTermsDays = table.Column<int>(type: "int", nullable: false),
                    Note = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    CommercialTerms = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    DiscountPercent = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false),
                    DiscountAmount = table.Column<decimal>(type: "decimal(19,2)", precision: 19, scale: 2, nullable: false),
                    GrossAmount = table.Column<decimal>(type: "decimal(19,2)", precision: 19, scale: 2, nullable: false),
                    LineDiscount = table.Column<decimal>(type: "decimal(19,2)", precision: 19, scale: 2, nullable: false),
                    DocumentDiscount = table.Column<decimal>(type: "decimal(19,2)", precision: 19, scale: 2, nullable: false),
                    NetAmount = table.Column<decimal>(type: "decimal(19,2)", precision: 19, scale: 2, nullable: false),
                    Status = table.Column<byte>(type: "tinyint", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Quotations", x => x.Id);
                    table.CheckConstraint("CK_Quotations_Money", "[GrossAmount]>=0 AND [LineDiscount]>=0 AND [DocumentDiscount]>=0 AND [NetAmount]=[GrossAmount]-[LineDiscount]-[DocumentDiscount] AND [NetAmount]>=0 AND [DiscountPercent] BETWEEN 0 AND 100 AND [DiscountAmount]>=0");
                    table.CheckConstraint("CK_Quotations_State", "[Status] BETWEEN 1 AND 10 AND [WarehouseKind]=3");
                    table.CheckConstraint("CK_Quotations_Terms", "[ValidUntil]>=[IssueDate] AND [PaymentTermsDays] BETWEEN 0 AND 365");
                    table.ForeignKey(
                        name: "FK_Quotations_BusinessPartners_CustomerId",
                        column: x => x.CustomerId,
                        principalSchema: "catalog",
                        principalTable: "BusinessPartners",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Quotations_Lookups_WarehouseKind_WarehouseId",
                        columns: x => new { x.WarehouseKind, x.WarehouseId },
                        principalSchema: "catalog",
                        principalTable: "Lookups",
                        principalColumns: new[] { "Kind", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Quotations_Users_ResponsibleUserId",
                        column: x => x.ResponsibleUserId,
                        principalSchema: "auth",
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "QuotationLines",
                schema: "orders",
                columns: table => new
                {
                    QuotationId = table.Column<int>(type: "int", nullable: false),
                    ProductId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Sku = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    ProductName = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                    UnitId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UnitKind = table.Column<byte>(type: "tinyint", nullable: false),
                    UnitName = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                    UnitFactor = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    Quantity = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    UnitPrice = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    ReferencePrice = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: false),
                    DiscountPercent = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false),
                    DiscountAmount = table.Column<decimal>(type: "decimal(19,2)", precision: 19, scale: 2, nullable: false),
                    GrossAmount = table.Column<decimal>(type: "decimal(19,2)", precision: 19, scale: 2, nullable: false),
                    LineDiscount = table.Column<decimal>(type: "decimal(19,2)", precision: 19, scale: 2, nullable: false),
                    DocumentDiscount = table.Column<decimal>(type: "decimal(19,2)", precision: 19, scale: 2, nullable: false),
                    NetAmount = table.Column<decimal>(type: "decimal(19,2)", precision: 19, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_QuotationLines", x => new { x.QuotationId, x.ProductId });
                    table.CheckConstraint("CK_QuotationLines_Money", "[Quantity]>0 AND [UnitPrice]>=0 AND [ReferencePrice]>=0 AND [UnitFactor]>0 AND [GrossAmount]>=0 AND [LineDiscount]>=0 AND [DocumentDiscount]>=0 AND [NetAmount]=[GrossAmount]-[LineDiscount]-[DocumentDiscount] AND [NetAmount]>=0 AND [DiscountPercent] BETWEEN 0 AND 100 AND [DiscountAmount]>=0 AND [UnitKind]=2");
                    table.ForeignKey(
                        name: "FK_QuotationLines_Lookups_UnitKind_UnitId",
                        columns: x => new { x.UnitKind, x.UnitId },
                        principalSchema: "catalog",
                        principalTable: "Lookups",
                        principalColumns: new[] { "Kind", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_QuotationLines_Products_ProductId",
                        column: x => x.ProductId,
                        principalSchema: "catalog",
                        principalTable: "Products",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_QuotationLines_Quotations_QuotationId",
                        column: x => x.QuotationId,
                        principalSchema: "orders",
                        principalTable: "Quotations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Orders_SourceQuotationId",
                schema: "orders",
                table: "Orders",
                column: "SourceQuotationId",
                unique: true,
                filter: "[SourceQuotationId] IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Orders_Quotation",
                schema: "orders",
                table: "Orders",
                sql: "([SourceQuotationId] IS NULL OR [Kind]=2) AND ([PaymentTermsDays] IS NULL OR [PaymentTermsDays] BETWEEN 0 AND 365)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_OrderLines_Pricing",
                schema: "orders",
                table: "OrderLines",
                sql: "([NetAmount] IS NULL AND [LineDiscount] IS NULL AND [DocumentDiscount] IS NULL AND [UnitFactor] IS NULL) OR ([NetAmount] IS NOT NULL AND [NetAmount]>=0 AND [LineDiscount] IS NOT NULL AND [LineDiscount]>=0 AND [DocumentDiscount] IS NOT NULL AND [DocumentDiscount]>=0 AND [UnitFactor] IS NOT NULL AND [UnitFactor]>0)");

            migrationBuilder.CreateIndex(
                name: "IX_QuotationLines_ProductId",
                schema: "orders",
                table: "QuotationLines",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_QuotationLines_UnitKind_UnitId",
                schema: "orders",
                table: "QuotationLines",
                columns: new[] { "UnitKind", "UnitId" });

            migrationBuilder.CreateIndex(
                name: "IX_Quotations_CustomerId_Id",
                schema: "orders",
                table: "Quotations",
                columns: new[] { "CustomerId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_Quotations_RequestId",
                schema: "orders",
                table: "Quotations",
                column: "RequestId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Quotations_ResponsibleUserId",
                schema: "orders",
                table: "Quotations",
                column: "ResponsibleUserId");

            migrationBuilder.CreateIndex(
                name: "IX_Quotations_WarehouseKind_WarehouseId",
                schema: "orders",
                table: "Quotations",
                columns: new[] { "WarehouseKind", "WarehouseId" });

            migrationBuilder.AddForeignKey(
                name: "FK_Orders_Quotations_SourceQuotationId",
                schema: "orders",
                table: "Orders",
                column: "SourceQuotationId",
                principalSchema: "orders",
                principalTable: "Quotations",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("IF EXISTS (SELECT 1 FROM orders.Quotations) THROW 51000, 'Preserve quotation history; roll back application code without downgrading this migration.', 1;");
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS orders.PriceAtQuantity;");
            migrationBuilder.DropForeignKey(
                name: "FK_Orders_Quotations_SourceQuotationId",
                schema: "orders",
                table: "Orders");

            migrationBuilder.DropTable(
                name: "QuotationLines",
                schema: "orders");

            migrationBuilder.DropTable(
                name: "Quotations",
                schema: "orders");

            migrationBuilder.DropIndex(
                name: "IX_Orders_SourceQuotationId",
                schema: "orders",
                table: "Orders");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Orders_Quotation",
                schema: "orders",
                table: "Orders");

            migrationBuilder.DropCheckConstraint(
                name: "CK_OrderLines_Pricing",
                schema: "orders",
                table: "OrderLines");

            migrationBuilder.DropColumn(
                name: "DeliveryAddress",
                schema: "orders",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "PaymentTermsDays",
                schema: "orders",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "SourceQuotationId",
                schema: "orders",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "DocumentDiscount",
                schema: "orders",
                table: "OrderLines");

            migrationBuilder.DropColumn(
                name: "LineDiscount",
                schema: "orders",
                table: "OrderLines");

            migrationBuilder.DropColumn(
                name: "NetAmount",
                schema: "orders",
                table: "OrderLines");

            migrationBuilder.DropColumn(
                name: "UnitFactor",
                schema: "orders",
                table: "OrderLines");

            migrationBuilder.DropColumn(
                name: "UnitName",
                schema: "orders",
                table: "OrderLines");
        }
    }
}
