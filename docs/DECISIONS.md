# Decisions

## MES · 30 November 2026

- Theo lệnh sản xuất → serial → trạm, giữ route cố định Assembly/Inspection/Packaging. PASS tiến một bước, FAIL giữ bước, mọi lần thử lưu riêng; serial hoàn tất không ghi thêm. Không sinh chứng từ kho/tài chính/BOM/MRP từ MES.
- Global event UUID và SHA-256 theo actor/lệnh/payload chuẩn hóa dùng chung API/CSV; marker giờ trạm trống không đổi khi retry. Khóa UUID theo thứ tự rồi khóa lệnh; thứ tự xử lý vẫn theo file, event/state/audit cùng transaction. Hủy chỉ khi chưa có event và có lý do/version. [API](MES_API.md).
- Report dùng thời gian server ghi nhận, kỳ Việt Nam, cutoff loại trừ; FPY cohort attempt 1 toàn lịch sử, pass theo mọi lượt và WIP dựng lại từ lịch sử tại cutoff. Giữ source time riêng. Runtime Events chỉ SELECT/INSERT, lịch sử không xóa. [Kế hoạch](MES_IMPLEMENTATION_PLAN.md).
- Tách WCAG/overflow MES thành runner Playwright độc lập `test:mes:a11y`, đủ ba engine và hai viewport, vì Firefox Windows 159 crash khi Axe nằm trong worker chuỗi thao tác dài. Không tắt quy tắc; functional E2E giữ đầy đủ luồng và ảnh. Runner tích hợp test-all/CI. [Bằng chứng](MES_VERIFICATION.md).

## V3 reporting, assistant and release · 29 November 2026

- Keep order-created cohorts, signed recognized invoices and posted cash separate. BI source/export uses the applied filters and same grants; warehouse workspace prunes nonoperational grants when Reports.View is absent. Missing historical line COGS remains unknown; whole-invoice totals may use their exact recorded cost when fully in scope. [E](V3_MILESTONE_E.md).
- Assistant uses bounded typed read services and fixed, permission-bound guide sources. Server owns figures/links; provider can only explain and cite known IDs. Owner/grant checks apply again on history/replay/feedback/final response. SQL admission reserves cost before external HTTP, with no transaction held across HTTP; an uncertain dispatch retains reservation and is never retried automatically. Provider stays disabled until separately configured. [F](V3_MILESTONE_F.md).
- Keep additive schema13 for rollback after feature data exists; do not downgrade through guarded history loss. Rehearse upgrades/restores under new MiniErp_Test names and compare history. Production templates separate runtime and migration credentials, do not seed and keep certificate verification enabled. No production deploy is implied by local acceptance. [G](V3_MILESTONE_G.md).

## V3 warehouse · 28 November 2026

Keep moving-average valuation per SKU/warehouse; FEFO selects physical lots only. Optional one-way lot activation requires zero stock/reservations everywhere and no open orders/editable warehouse drafts. Shared tracking locks precede normal writes; exclusive cutover precedes product checks. Preserve exact source lots for returns/reversals and reject legacy sources without lot evidence. Barcode identities freeze unit/factor and cannot be reassigned. [Rules and acceptance](V3_MILESTONE_D.md).

## V3 quotation/pricing · 28 November 2026

- Snapshot applied/reference prices, source ID/code, SKU/name, UOM/factor, explicit line/document discounts, net amount and payment/delivery terms. Retained commercial keys preserve snapshots on unrelated edits; refresh or changed customer/date/quantity uses current rules. Copies always reprice, while exact command retries return the prior draft.
- Price precedence is customer, group, general; then priority, qualifying quantity, newest start and binary code order. Dates are inclusive. Use catalog sale price when no tier qualifies, including a valid zero price. Base UOM/factor 1 until C; never reinterpret old-unit tiers.
- Compare the previewed applied/reference price, unit/factor and source token at save. Keep create identity independent of preview preconditions. Lock and create quotation-to-SO once, with the normal approval/credit process still ahead.
- Allocate document discounts and partial fulfillment/return values through exact cumulative cents/ticks. Keep old order snapshot fields null. Use the same Domain/SQL arithmetic; changes to reporting, credit exposure and finance travel with those snapshots.
- Serialize price-list/group writes against resolution with a transaction-owned application lock. Hold reference locks through commit. Catalog base-unit changes take the product write lock before usage checks and are rejected once an order/stock document exists. Archive unchanged price/member references without rewriting history.
- Additive migrations 9–10, restrictive FKs, rowversions and guarded downgrade protect history. B caps 20 tiers/list and 30 members/group to retain complete structured audit snapshots. Pricing.Manage is independently assignable/admin-only by default. [Full contract and evidence](V3_MILESTONE_B.md).

## V2 milestone 3 · 27 November 2026

- Exposure is current positive net receivable debt per order plus approved unbilled commitments. Partial fulfillment moves value between these components instead of counting it twice. Excess credit in another order does not finance the candidate. A zero limit is unlimited; equality with a positive limit is permitted.
- `Sales.OverrideCreditLimit` authorizes approval above a positive limit with reason, without replacing sales approval or maker/amount checks. `Finance.ChangeCreditLimit` separately protects every amendment to an established customer limit; creation retains its initial policy and dedicated audit event. Both new grants are independently assignable and admin-only by default.
- Full payment/refund correction appends one immutable source-linked reversal with actor, timestamp, reason and request identity. Preserve original payment/allocation content. Reject unsupported surviving refunds; reverse dependent refunds first, without automatic cascade.
- Lock partner before ascending source orders across credit approval, payment and correction. Do not backdate cash/correction before relevant invoice/payment/reversal facts. Historical reads apply inverse effects at their own timestamps; current exposure and cutoff statements serve different questions.
- Statement cash rows represent individual invoice allocations with signed debt effects. Offset oldest invoices within the same order and direction. Closing/overdue totals cover the entire cutoff scope, independently of pagination.
- Give the dated Minh An scenario its own empty warehouse, `DEMO-TD` (Kho mô phỏng tín dụng). The six-month sales history uses `DEMO-LS`. Mixing older event dates with an already valued position would break its historical running balance. Verify the receipt, issue, reserved quantity and moving average before marking this fixture complete.

## V2 reporting and costing

- Vietnam operational periods use UTC+07:00. Keep UTC event timestamps and range predicates on the original timestamp columns. Perform calendar-day grouping only after filtering.
- On new sales, persist each stock line’s two-decimal posted COGS under the order lock in the posting transaction. A partial return receives its proportional share of the remaining recorded SKU cost. Returning the last unit of that SKU releases its exact residual. A reversal copies the original snapshots. Warehouse moving average continues to use four decimal places.
- Retain document-level costing for any order with an unattributed historical sales fulfillment. The migration adds a nullable column with a nonnegative check. Source-cost diagnostics skip incomplete line attribution. No historical allocation is inferred.
- For V1 commercial revenue, reconstruct the original line amount as the difference between two cumulative rounded amounts for the same order, SKU and shipment/return stream. Reverse the source amount verbatim. This keeps a rounding cent with the actual product on a later multi-line shipment.
- Use serializable reads where a report compares multiple sources or result sets. Materialize expensive reusable groups for reconciliation. Binder parameters for exact finance cutoffs use `datetime2(7)`. SQL money aggregates are narrowed to `decimal(28,2)` before subtraction so SQL Server retains cents.
- Cost visibility uses existing grants. Procurement and catalog price entry, historical stock valuation and internal financial balances serve different business tasks. [Permission matrix](API_PERMISSION_MATRIX.md)

- Use the existing SQL Server 2022 Developer instance with separate MiniErp and MiniErp_Test databases. No runtime installation or service modification is needed for local verification.
- Use one ASP.NET Core process and one SQL Server database. Group by module in code and schema. Keep order documents separate from inventory postings and finance entries so each records the time and quantity of its own event.
- Use EF Core migrations and tracked writes. Use Dapper with SQL views and procedures for reporting reads.
- Use Identity and short-lived JWTs held in memory. Keep the rotating session credential in a browser cookie and retain only its hash in SQL Server.
- Serve browser requests through the Vite development proxy and the production frontend origin. Validate the origin for cookie operations.
- Use an operations-focused Vietnamese UI. Choose a flat, high-contrast utility layout with a deep pine accent and table-first workflows based on the product brief.
- Share a typed lookup table for categories, units, warehouses and payment methods. Composite foreign keys include the lookup kind so SQL Server rejects a unit assigned as a category. Customers and suppliers share a partner table with codes unique per kind.
- Keep the development API executable in .work/api-run so the Windows process does not lock the MSBuild output. Stop only processes that match the MiniErp entry points.
- Use moving average per warehouse and product, rounded to four decimal places. Capture issue cost in the ledger at posting and carry it into the destination for a transfer.
- Reverse only a document that is still the latest movement across every affected position. Later corrections use a new adjustment. A count draft captures the balance versions at entry and requires a recount when stock changes.
- The Inventory.Post grant permits creating, editing drafts, posting, cancelling and reversing warehouse documents. Inventory.View gates the document and balance reads.
- Pin the Hook Form Zod adapter at 5.2.2 and regenerate the npm graph in an empty directory. The verified toolchain uses ESLint 10 and Node 24.
- Purchase and sales share order and fulfillment tables. Kind-scoped policies separate their actions. A credit uses the original order, merchandise quantities and actual posted costing.
- Use a dedicated demo warehouse and a development-only clock to create real historical movements through the same posting, settlement and validation code. Stable request keys and one seed marker protect repeat runs.
- PDF output uses the browser print layout. Product workbooks are ordinary XLSX with bounded ZIP/XML validation. Scanner keyboards can enter the existing SKU search.

## V2 draft and approval policy

- Separate maker and approver using audit actor IDs: creator, latest editor and latest submitter cannot approve without `Orders.SelfApprove`. Unknown legacy creators conservatively require that override. Do not fabricate maker IDs during migration.
- Configure an optional positive `Orders__ApprovalThresholdVnd`; rounded order totals at or above it require `Orders.ApproveAboveLimit` in addition to module approval. Leaving it unset disables the amount gate. Neither override is a default Manager grant.
- Draft/returned orders can be edited, returned orders must change before resubmission, and rejected orders are terminal. Require reasons for rejection, revision and cancellation. Cancelling a partial order releases only remaining reservations and preserves shipped quantities and invoices.
- Compare rowversions on draft writes. Preserve normalized original create fingerprints across edits, including legacy drafts. Exact transition retries compare the submitted version, actor and reason; avoid repeated audit or ledger effects. A draft PUT with an uncertain result requires reload rather than automatic content restoration.
- Keep hidden stock costs server-owned during edit: retained products preserve omitted/null values; new restricted receipt products use their own current purchase-price snapshot. Explicit edit costs require valuation visibility. Receipt creation retains its existing explicit cost rule.
- Require explicit fresh-count confirmation for every count edit. Read document headers, lines and history coherently, and isolate tracked write state after rollback. History exposes action/UTC actor/reason metadata; it does not retain old draft contents for restoration.
