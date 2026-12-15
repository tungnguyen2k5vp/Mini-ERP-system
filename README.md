# MiniErp

A Vietnamese operations application for small distributors. It uses a .NET 10 modular monolith, SQL Server 2022 and a React/TypeScript client. The goal is to trace operational documents, inventory and internal finance from the same underlying records.

Trace a purchase receipt or a sales shipment from its approved order through the stock ledger, internal invoice and cash allocation. The Vietnamese dashboard uses posted SQL Server records, including returns and corrections. V3 milestones A–G are delivered locally through migration 13; the final three-engine regression passed 98/98. Production deployment and the real AI provider remain outside verified local operation. [Tiếng Việt](README.vi.md) · [V3 milestones](docs/UPGRADE_V3_PLAN.md) · [Verification](docs/TEST_REPORT.md) · [Handover](docs/HANDOVER.md)

The MES extension adds migration 14 for serial production and quality reporting. [MES verification](docs/MES_VERIFICATION.md) records its own tests and scope.

## Available workflows

Sales approval checks the customer's outstanding invoices and approved unbilled orders against their credit limit. A zero limit allows unlimited credit. Overrides require a reason and a separate grant. Finance users with reversal permission can correct posted payments and refunds and see the effect in the partner statement on the day of reversal. [Finance rules](docs/FINANCE.md)

Open the partner statement for **Công ty Phân phối Minh An**. After a partial shipment from **Kho mô phỏng tín dụng** (`DEMO-TD`) and a corrected receipt, the customer owes 360,000 VND. A further 120,000 VND is committed, leaving 20,000 VND available. [Demo steps](docs/DEMO_GUIDE.md)

Purchase orders, sales orders and standalone stock drafts support version-checked edits. Reviewers can return an order for revision or reject it with a recorded reason. Document history identifies the actor for each step. Open orders past the promised date appear in the dashboard queue. [Workflow and approval rules](docs/BUSINESS_WORKFLOWS.md)

| Area | What to try |
| --- | --- |
| Access and catalog | Search products through the bounded picker, edit with row versions, then inspect permitted before/after fields in structured audit. Drafts survive reauthentication in the same tab. [A](docs/V3_MILESTONE_A.md) |
| Quotations and pricing | Resolve tiered prices for a customer, group or general price list. Review discounts and print the quotation. Convert an accepted quote to one linked sales draft with its agreed pricing and unit facts. [B](docs/V3_MILESTONE_B.md) |
| Replenishment and units | Explain reserved stock, expected purchases and unreserved demand by SKU and warehouse. Review suggested purchase quantities and create checked drafts. Enter packs or cases while stock stays in base units. [C](docs/V3_MILESTONE_C.md) |
| Barcodes and lots | Register a barcode against a frozen pack conversion. Use keyboard scan entry and trace lot receipts, transfers, returns and reversals. FEFO selects physical stock while valuation uses moving average. [D](docs/V3_MILESTONE_D.md) |
| Management BI | Compare order cohorts, posted revenue, recorded cash, supplier performance and stock turnover. Drill into permitted sources and download XLSX using the applied filters. [E](docs/V3_MILESTONE_E.md) |
| Read-only assistant | Open permitted Vietnamese guides and conversation history. The preview has the external provider disabled. Integration tests exercised typed evidence, source links and provider behavior with simulated HTTP responses. [F](docs/V3_MILESTONE_F.md) |
| Production and quality | Create and release serial orders, record Assembly → Inspection → Packaging results, retry by UUID, import an atomic CSV and compare first-pass yield with per-attempt pass rates and historical WIP. [Guide](docs/MES_GUIDE.md) · [Demo](docs/MES_DEMO.md) |

Reconciliation keeps stock and finance exceptions linked to their sources as of a Vietnam business-day cutoff. Open **Báo cáo tồn kho → Đối soát hiện tại** or **Công nợ & thanh toán → Đối soát**. [Permissions](docs/API_PERMISSION_MATRIX.md)

| Sales analysis | Lot trace on mobile |
| --- | --- |
| ![Sales BI from real posted and draft records](docs/screenshots/v3-e-bi-sales-1280.png) | ![Lot trace with linked stock documents](docs/screenshots/v3-d-lot-trace-390.png) |

[Quotation PDF](docs/screenshots/v3-b-quotation.pdf) · [Purchase planning](docs/screenshots/v3-c-planning-1280.png) · [Assistant preview](docs/screenshots/v3-f-assistant-disabled-390.png)

## Local setup

Run from the repository directory in PowerShell.

~~~powershell
.\scripts\check-environment.ps1
.\scripts\setup.ps1
.\scripts\migrate-db.ps1
.\scripts\seed-demo.ps1
.\scripts\start-dev.ps1
~~~

Open the [application](http://localhost:5186). The development seed creates admin@minierp.example using the password in the local, ignored .work/dev.env.json. OpenAPI is available at [openapi/v1.json](http://127.0.0.1:5168/openapi/v1.json). Use scripts/stop-dev.ps1 to stop this project's two development processes. The database is retained.

## Architecture and tests

- [Architecture](docs/architecture/ARCHITECTURE.md), [database ERD](docs/diagrams/ERD.md) and [transaction sequences](docs/diagrams/SEQUENCE_DIAGRAMS.md)
- [Deployment and configuration](docs/DEPLOYMENT.md), [API](docs/API_DOCUMENTATION.md) and [security](docs/SECURITY.md)
- [Actual build and test results](docs/TEST_REPORT.md) and [known issues](docs/KNOWN_ISSUES.md)
- [Repository references](docs/REPOSITORY_REFERENCES.md) and [.NET skill inventory](docs/SKILLS_INVENTORY.md)
- [14-minute V3 demo](docs/DEMO_GUIDE.md), [SQL performance](docs/SQL_PERFORMANCE.md), [CV notes](docs/interview/CV_PROJECT.md) and [interview questions and exercises](docs/interview/README.md)

Run scripts/test-all.ps1 to use the isolated MiniErp_Test database and check the frontend. Add -Browser after setting up the running development services to exercise the real UI with Playwright.

## License

MiniErp is provided under the [MIT license](LICENSE). See the [repository references](docs/REPOSITORY_REFERENCES.md) for third-party attribution.
