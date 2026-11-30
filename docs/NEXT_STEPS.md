# Next steps

## V3 local delivery · 29 November 2026

A–G are complete within the local delivery scope. Final browser regression passed 98/98 after separating it from heavy SQL recovery work. Read [G evidence](V3_MILESTONE_G.md), [test results](TEST_REPORT.md), [D rules](V3_MILESTONE_D.md) and [F boundaries](V3_MILESTONE_F.md) before making further changes. Preview: `MiniErp_Test_V3_Browser_20261127`, API 5168/web 5186, migration 13. Keep nullable historical snapshots null and preserve all posted facts.

No additional application module is waiting for implementation in the agreed A–G scope. Follow-up environment checks are distinct from shipped local features: real AI provider integration/billing, physical scanner/camera/printer, manual assistive-technology review, and actual production TLS/certificates/runtime/network behavior. Docker engine was unavailable for the production-template startup check. Do not activate a provider, start public deployment, purchase services or change personal tooling as part of these checks without the corresponding authorization.

Retain B/C safeguards: exact net allocation, frozen factors, input-only retry identities, transaction locks, separate planning coverage, coherent source reads and protected audit fields. Any new migration must be rehearsed on an isolated DB and compared against history.

- Use the supplier-to-payment and customer-to-payment walkthroughs in [the demo](DEMO_GUIDE.md). Record follow-up product decisions against observable business rules and the regression suite.
- Inspect the latest [verification](TEST_REPORT.md), [deployment evidence](DEPLOYMENT.md) and [SQL measurements](SQL_PERFORMANCE.md) before repeating environment-dependent checks.
- Order status tracks fulfillment and finance tracks settlement separately. Legacy orders retain unit-price-only behavior; quotations and converted SO lines carry explicit discount/net snapshots.
- The portfolio includes quotations/pricing, unit conversions, keyboard barcode entry, optional lots/expiry, planning and BI. Statutory accounting and electronic tax invoices remain outside this product. The AI provider is deliberately disabled; guides and private history remain available.
- For a public deployment, separately authorize the target and verify TLS, environment-specific credentials and recoverability there. The local restore drill and development Compose configuration cover only their named targets.
