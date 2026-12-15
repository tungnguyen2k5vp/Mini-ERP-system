# Tasks

- [x] MES order-first: lệnh/serial/trạm, CSV atomic/replay, audit, permissions và quality report. [Kế hoạch](MES_IMPLEMENTATION_PLAN.md)
- [x] Migration 14, bảo toàn lịch sử 13→14, runtime SQL, demo 10 serial và retry bằng API thật. [Kiểm chứng](MES_VERIFICATION.md)
- [x] MES 9/9 browser cases trên ba engine, desktop/mobile render và review độc lập; phục hồi retry bị từ chối rõ ràng không khóa biểu mẫu.
- [x] Hoàn tất 98 ca ERP cũ qua các run/rerun đã lưu và 36/36 WCAG/overflow đủ 2.0/2.1 A/AA; chốt bàn giao MES.

- [x] V3 A bounded lookup, trusted proxy, rotation concurrency, reauthentication draft retention, structured catalog/access audit, additive migration rehearsal and order-form refactor. [Evidence and boundaries](V3_MILESTONE_A.md)
- [x] V3 B quotation lifecycle, price lists/groups, immutable monetary/source snapshots, once-only conversion, partial delivery/return/payment/refund/reversal regression, print and mobile review. [Evidence and base-UOM limits](V3_MILESTONE_B.md)
- [x] V3 C SKU/warehouse inventory policies, projected quantities with source links, explained PO-draft recommendations and alternate UOM conversion. [Evidence](V3_MILESTONE_C.md)
- [x] V3 D barcode, optional lot/expiry tracking, physical FEFO and traceability without changing moving-average valuation. [Evidence](V3_MILESTONE_D.md)
- [x] V3 E role BI, filtered source-linked reports and UI verification. [Evidence](V3_MILESTONE_E.md)
- [x] V3 F permission-bound read-only assistant with explicit unconfigured state and provider limits. [Evidence and provider boundary](V3_MILESTONE_F.md)
- [x] V3 G final security/performance/recovery verification and portfolio documentation. [Local evidence and unverified production boundary](V3_MILESTONE_G.md)

- [x] V2 draft edits, return for revision, resubmission, controlled approval, terminal rejection, cancellation reasons and late-order queues. [Workflow matrix](BUSINESS_WORKFLOWS.md)
- [x] Implement V2 customer exposure, controlled credit-limit edits, immutable payment/refund correction and cutoff statements. [Contracts](FINANCE.md)
- [x] Verify migration from M2 with history, fresh installation, seed replay, SQL concurrency and three browser engines. [M3 evidence](TEST_REPORT.md)
- [x] M4 quotation lifecycle, accepted quotation conversion, pricing and discount snapshots delivered in V3 B. [Verified scope](V3_MILESTONE_B.md)

## Earlier V1 delivery evidence (through 27 November 2026)

- [x] Inspect the existing solution, handover and project instructions. Outline acceptance gates in [implementation plan](IMPLEMENTATION_PLAN.md).
- [x] Clean npm and locked NuGet installs. Dependency advisory checks and existing regression suite.
- [x] Purchase and sales orders, approvals, partial receipts/shipments, reservations, cancellation, linked returns and reversals.
- [x] Internal invoices, credit offsets, cash-backed refunds, multi-invoice payments, aging and reconciliation.
- [x] Dashboard, stock and margin reporting, filtered search, audit, notifications, catalog XLSX, A4 output and responsive UI.
- [x] Real six-month demo, diagrams, portfolio guides, interview material and runnable SQL exercises.
- [x] Non-destructive copy-only backup, restore under a new name and database integrity check.
- [x] SQL benchmark with 100,000 added movements in a transaction on a restored copy. [Measurements](SQL_PERFORMANCE.md)
- [x] Compose startup and same-origin login on Windows Docker Desktop and Ubuntu GitHub Actions. [Deployment evidence](DEPLOYMENT.md)

See [test results](TEST_REPORT.md), [SQL evidence](SQL_PERFORMANCE.md) and [remaining scope](NEXT_STEPS.md).
