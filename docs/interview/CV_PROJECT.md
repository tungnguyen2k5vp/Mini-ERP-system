# MiniErp · CV project description

## Tiếng Việt

Hệ thống Mini ERP cho doanh nghiệp phân phối, dùng ASP.NET Core, SQL Server và React. Hỗ trợ báo giá, mua bán, hoạch định tồn kho nhiều địa điểm, truy xuất lô, công nợ và báo cáo có liên kết đến chứng từ nguồn.

## English

Mini ERP for distribution, built with ASP.NET Core, SQL Server and React. It covers quotation pricing, purchasing, sales, multi-warehouse inventory, operational finance and source-linked analytics.

## V3 CV bullet points

- Built versioned quotations and tiered customer pricing with frozen discount and unit snapshots. Tested once-only sales order conversion under concurrent requests and exact cent allocation through partial deliveries and returns. [Quotation and pricing evidence](../V3_MILESTONE_B.md)
- Implemented SKU and warehouse planning with source-linked purchase draft suggestions, frozen pack conversions, barcode lookup and physical FEFO picking with moving-average valuation. [Planning and units](../V3_MILESTONE_C.md) · [Lots and barcodes](../V3_MILESTONE_D.md)
- Developed sales, purchasing and warehouse BI with source drill-down and permission-aware XLSX exports. Tested exact invoice totals and incomplete attribution for historical costs. [BI evidence](../V3_MILESTONE_E.md)
- Built a read-only ERP assistant over typed reports and permission-checked guidance. Verified citation validation, quota concurrency, replay and revoked access with simulated provider responses. [Assistant evidence](../V3_MILESTONE_F.md)

## Core ERP CV bullet points

- Built source-level stock and finance reconciliation in SQL Server, including independent per-line reservation checks, cash-backed refund diagnostics and permissioned cost exceptions.
- Preserved historical ERP records while introducing per-SKU COGS snapshots. Rehearsed the migration on populated V1 data and verified ten business tables by SHA-256.

- Built versioned .NET 10 APIs and a Vietnamese React interface for catalog, partners, role administration and inventory.
- Implemented transactional stock posting, document-linked reversals and moving weighted-average costing with EF Core.
- Enforced SQL Server referential integrity, unique business keys and optimistic concurrency via rowversion.
- Queried a SQL view and parameterized stored procedure using Dapper for inventory balance and low-stock reports.
- Tested authentication, database rules, stock conflicts and browser workflows using xUnit, WebApplicationFactory, SQL Server and Playwright.
- Linked approved orders, partial shipments, stock reservations, returns and internal invoices in a shared SQL transaction. Enforced idempotent posting and tested competing reservations and allocations.
- Built aging, reconciliation and gross-profit reporting from signed documents and recorded inventory costs, including unpaid and cash-backed returns.

See [test results](../TEST_REPORT.md) for verified scenarios and the current checkpoint.
