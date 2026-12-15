# Test report

## MES · 30 November 2026

The MES slice uses migration 14 and an isolated SQL Server database. `dotnet test MiniErp.sln --no-build --no-restore --logger trx --results-directory .work/mes/full-sql` completed with **Passed: 27, Failed: 0, Skipped: 0** for unit tests and **Passed: 143, Failed: 0, Skipped: 1** for integration/application tests; the skip is the opt-in 100k product capacity test. The final exact MES filter completed **3 unit + 10 integration, 0 failed, 0 skipped**, including JSON/CSV 1 MiB limits. Debug and Release builds passed with 0 warnings/errors; EF found no pending model changes. [Detailed evidence and boundaries](MES_VERIFICATION.md).

The demo imported 25 events once and replayed 25 duplicates: 7 completed, 3 WIP, Inspection FPY 75% and per-attempt pass 77.7778%. COPY_ONLY restore and migration 13→14 preserved every prior business-table fingerprint. Runtime grants allowed valid MES operations and rejected nine prohibited operations before rollback cleanup. Frontend lint/typecheck/10 Vitest/production build passed. MES functional tests passed **9/9** across three engines; the independent WCAG 2.0/2.1 A/AA and overflow runner passed **36/36** at 1280/390 px. All **98 distinct existing ERP browser cases** have passing evidence across the initial run and reruns: 40 Chromium, 29 Firefox, 29 WebKit. The initial planning SQL timeout and a quotation-test state synchronization race remain recorded; this is not a new uninterrupted 98/98 run. [Exact runs, fixes and evidence](MES_VERIFICATION.md).

## GitHub merge verification · 30 November 2026

The first V3 GitHub run [46222740430](https://github.com/tungnguyen2k5vp/Mini-ERP-system/actions/runs/46222740430) passed the Release build, **24 unit + 132 SQL integration tests** (one capacity opt-in skipped), frontend checks and **98 browser cases**, then failed the Compose runtime dashboard read with HTTP 500. This is a failed overall CI run, not a completed release pass.

The restricted runtime principal lacked EXECUTE on `orders.PriceAtQuantity`; local impersonation reproduced SQL error 229 on an isolated restored test database. The provisioner now grants execution of that exact function. The focused SQL regression run passed **4/4** (`.work/v3/merge-runtime-tests.log`), exercising actual provisioner grants and checking that schema execution, DDL and financial/audit writes remain unavailable; Compose logs are now collected for future diagnostics. Full verification is repeated on the pull request before merge.

The first PR run [46350768629](https://github.com/tungnguyen2k5vp/Mini-ERP-system/actions/runs/46350768629) passed backend/frontend but ended at **97/98** browser cases, before Compose. The Firefox audit test expanded a result before its debounced search/entity request finished; the final DOM snapshot showed the replacement list with collapsed details. The test now waits for the exact filtered response and displayed row count before opening the timeline, retaining all before/after/source-link assertions without retries or longer timeouts. All **9/9** independent repetitions (three per engine) then passed locally (`merge-audit-repeats-ready.log`); the earlier local attempt stopped at connection refused before the preview was restarted. The failed hosted run remains recorded separately from subsequent verification.

## Latest V3 evidence · 29 November 2026

F: **24 unit + 131 integration/application passed**, one opt-in capacity skipped; **9/9 assistant browser cases** across Chromium/Firefox/WebKit; frontend typecheck/lint/build/**10 Vitest**, desktop/mobile Axe/overflow and independent visual review passed. Migration13 matches the EF model and preserved measured commercial/unit/barcode/lot history. The real AI provider remains disabled/unconfigured; provider success uses a fake HttpMessageHandler and the reconnect browser case explicitly mocks transport. [F implementation and evidence](V3_MILESTONE_F.md).

G security fix: **24 SQL integration cases passed, 0 failed, 0 skipped** for `SecurityBoundaryTests|OrderTests|OrderCreditTests`, including the new inaccessible-order-ID regression. This filtered command matched no unit cases, so it is not counted as a unit run. Current npm/NuGet advisories report zero vulnerabilities; the runtime database-principal probe exercised assistant DML/feedback/applock, verified restricted grants and rolled back every change.

G recovery: COPY_ONLY/CHECKSUM/VERIFYONLY/restore/CHECKDB and every business-table fingerprint matched on a new schema13 restore. A separate migration8 restore upgraded to13 with unchanged prior history/product/audit fingerprints and clean CHECKDB. Offline production Compose/shell checks passed; Docker engine was unavailable for runtime/TLS verification. Seven local read routes passed 154 requests and shape checks; [measurements](SQL_PERFORMANCE.md) and [G evidence](V3_MILESTONE_G.md) give exact scope.

Final browser regression passed **98/98 in 13.0 minutes**, with **0 failures/skips**: 40 Chromium, 29 Firefox and 29 WebKit. It covers all existing commercial, inventory, finance, access and V3 workflows; configured responsive/Axe assertions passed. Prior G attempts retain 17 pass + one stale navigation assertion, then 44 pass + one BI timeout during concurrent CHECKDB; the unchanged Firefox BI case passed alone **1/1**. Only `.work/v3/g-browser-quiet.log` is the final complete G pass. No retry or longer timeout was used to obtain it. Generated baseline screenshots were archived and restored to their original bytes; A–F V3 captures remain.

Final solution Release build passed with **0 warnings, 0 errors** (`g-release-build.log`). Documentation checks verified 50 fully structured V3 interview questions/350 fields, local source links and ten balanced Mermaid diagrams; diagrams were not independently rendered. No new package, production service or paid provider was installed/configured.

E: **24 unit + 120 integration/application passed**, one opt-in capacity skipped. **9/9 BI browser cases** passed across three engines, covering source and workbook scope, saved filters, role restrictions and the dedicated warehouse workspace. Frontend typecheck/lint/build/**10 Vitest** passed; desktop/mobile Axe/overflow and independent UI review passed. E adds no migration. Failed runner/locator/focus runs and four fixed review findings are retained in [E evidence](V3_MILESTONE_E.md).

D: migration 12 retained measured historical hashes. **24 unit + 110 integration/application passed**, one opt-in capacity skipped; **34/34 Chromium** and **4/4 Firefox/WebKit D cases** passed. A final capture-only barcode rerun passed **1/1**. Frontend typecheck/lint/build/**10 Vitest** passed, EF has no pending model changes, checked Axe/overflow passed, and independent desktop/mobile UI verdict is **ship**. Failed SQL/browser attempts and their fixes remain recorded. Physical hardware scanning, camera and printing were not tested. [D rules, limits and evidence](V3_MILESTONE_D.md).

C: migration 11 preserved measured historical hashes on the preview database. Fresh `MiniErp_Test_V3_C_Clean_20261128` passed **24 unit + 101 integration/application**, one opt-in capacity skipped. A later audit-only masking regression passed with all **5 targeted PlanningTests**; the full suite was not rerun after adding that case. **32/32 Chromium**, **6/6 C cases across three engines**, frontend typecheck/lint/build and **8 Vitest** passed. The final selected-unit price description passed **3/3 additional engine runs** (`c-price-basis.log`) and independent UI verdict **ship**. Desktop/mobile captures were inspected; checked Axe/overflow checks passed. [C rules and exact evidence](V3_MILESTONE_C.md).

B: `.work/v3/pricing-final-sql` (upgraded database) and `pricing-clean-sql` (fresh database, ten migrations) each passed **23 unit + 91 integration/application cases**, with one opt-in capacity case skipped. `.work/v3/pricing-browser-final.log` passed **9/9 B cases across Chromium/Firefox/WebKit**. Frontend lint/typecheck/build and **8 Vitest** passed. Migration rehearsal retained all measured common historical fields and hashes, including existing quotations and net amounts. [B rules, exact evidence and earlier failed runs](V3_MILESTONE_B.md).

Final UI review: after the new data router, `.work/v3/regression-chromium.log` passed **30/30** routes/workflows, including the original catalog, warehouse, order, finance, identity, audit and session cases. Reviewer requested that price details be directly readable on mobile. Mobile details now stack semantic product/amount rows; `.work/v3/pricing-mobile-finish.log` passed **9/9** across all three engines afterward, and frontend typecheck/lint/build/8 Vitest passed again. Axe found no violations in the checked desktop/mobile details/editors, and no page overflow. The independent verdict scored both listed UI fixes resolved, **ship**, with linked-source interaction covered by browser tests rather than independently exercised by the image-only reviewer. Design detector returned `[]` before that fix pass. EF found no pending model changes. The whole 30-case run preceded the final presentation-only mobile change; its affected B tests were rerun afterward.

Screenshot hygiene: 29 tracked baseline PNG/PDF captures overwritten by regression were archived under `.work/v3/regression-screenshots/` and restored byte-for-byte from HEAD after confirming no pre-existing screenshot edits. New V3 captures/PDF remain. No source reset or blanket Git restore was used.

[Milestone A verification](V3_MILESTONE_A.md) records 14 unit/79 SQL-backed and application integration passes, 7 Vitest, successful lint/typecheck/build, 27 Chromium regression passes, and 15 final V3 cases across three engines. One earlier Firefox test-race failure and its corrected real-UI logout rerun are explicitly retained. Capacity ran separately with 10,000 and 100,000 products; additive migration fingerprints and actual Nginx/cookie/rate-limit checks passed. Older sections below are historical, not the current V3 acceptance status.

## V2 milestone 3 · 27 November 2026

| Surface | Observed result |
| --- | --- |
| Backend and SQL Server | Debug build passed with zero warnings and errors. On `MiniErp_Test_M3_Verified_20261127`, 14 unit and 75 integration tests passed with zero skips. They include concurrent approvals for one customer across different SKUs, a competing limit reduction, fractional cents, concurrent refund/reversal, retry after rollback, and historical cutoffs at single-tick precision. TRX files are in `.work/m3-sql-verified`. |
| Upgrade from milestone 2 | The exact `f147aa8` binary created the six-migration preview with 300 orders, 373 stock documents, 370 invoices, 200 payments and 1,849 audit events. Before/after migration 7, the history verification output had the same SHA-256, `BC7A29B0FD5C61D8273F96B7C293373CD3C14B6449D81710CEC4FCF6B3FD77D9`. A second rehearsal on a previously exercised database also matched, including 363 orders, 469 stock documents, 406 invoices, 217 payments, 226 allocations and 2,767 events. EF found no pending model changes. |
| Fresh installation and seed replay | Ran all seven migrations from empty and separately upgraded the seeded M2 preview. Ran the final seed twice on each. Counts and SHA-256 values for 15 business/audit tables, including rowversions, were identical within each pair. Each database had one historical seed marker and one credit correction completion marker. The dedicated warehouse received 10 and issued 8 units, held 2 on hand and reserved, and kept a 45,000 VND moving average. |
| Live demo | Logged in as Administrator and Manager on the upgraded preview. The Manager's four statement entries were +480,000, −180,000, +180,000 and −120,000 VND. Both closing and overdue debt were 360,000 VND. Current exposure included a further 120,000 VND committed, leaving 20,000 VND available. [Desktop](screenshots/v2-m3-minh-an-1280.png) · [Mobile](screenshots/v2-m3-minh-an-390.png) |
| Frontend | ESLint, TypeScript, all three Vitest cases, Vite production build and the manual Impeccable detector passed. The build emitted two upstream Zod annotation notices. |
| Browser | All 44 Playwright cases passed together on the upgraded preview. Chromium ran 22, Firefox 11 and WebKit 11. Each engine exercised override approval, shipment, payment, a lost reversal response, stable retry identity, signed statement entries and denial of an over-limit Manager approval. The deliberately inconsistent statement link corrected its direction, retained the customer and linked the proper sales order. |
| Responsive and accessibility | The statement passed axe and horizontal page-overflow checks at measured widths of 320, 390, 768, 1024, 1280 and 1440 CSS pixels in each engine. Inspected the dated Minh An statement and both workflows at desktop and mobile sizes. [Override desktop](screenshots/v2-m3-order-credit-override-1280.png) · [Override mobile](screenshots/v2-m3-order-credit-override-390.png) · [Reversal desktop](screenshots/v2-m3-payment-correction-1280.png) · [Reversal mobile](screenshots/v2-m3-payment-correction-390.png) |

An earlier local run exposed depleted shared stock and a race when opening the payment form immediately after selecting a supplier. Consuming tests now receive the missing stock through the real warehouse flow, the ordinary shipping test uses its own customer, and payment editors bind their commands to the current partner. The passing run is in `.work/m3-browser-verified`.

## V2 milestone 2 · 27 November 2026

| Surface | Observed result |
| --- | --- |
| .NET and SQL Server | The build had zero warnings and errors. All 14 unit tests and 59 SQL Server integration tests passed with zero skips. Two Purchasing Staff accounts edited one rowversion through HTTP. Exactly one edit succeeded, the other returned 409, and the persisted header, lines and audit actor matched the winner. A separate writer hit SQL lock timeout 1222 while a caller held an order detail read in a READ COMMITTED transaction, then saved successfully after release. The suite also covered the state matrix, inclusive approval threshold, create/post retries, rollback and scope reuse. |
| Migration with history | Upgraded the five-migration `MiniErp_Test_V2_Browser` to `20261127025043_DocumentWorkflow`. Eleven table projections had identical counts and SHA-256 digests, including rowversions, 312 orders, 397 stock documents, 498 movements, 386 invoices, 208 payments and 2,093 audit events. The separate digest of three existing attributed sales lines also matched. EF reported no pending model changes. |
| Browser | All 38 Playwright cases passed in one local run. Chromium ran 20, Firefox and WebKit ran nine each. Each engine exercised review and resubmission, stale edits in two tabs, recount and cancellation, restricted receipt costs, and saving an open editor after its background GET failed. The last check verified the unsaved note, original version and successful PUT. Axe reported zero violations on the order history and financial reconciliation checks. |
| Responsive UI | The review screen passed page-overflow checks at measured widths of 320, 390, 768, 1024, 1280 and 1440 CSS pixels in all three engines. Editor captures cover 390 and 1280 pixels. The terminal-state screen shows the reason and the action history. [Desktop history](screenshots/v2-workflow-order-workflow-1280.png) · [Mobile history](screenshots/v2-workflow-order-workflow-390.png) · [Order edit](screenshots/v2-workflow-order-editor-1280.png) · [Mobile order edit](screenshots/v2-workflow-order-editor-390.png) · [Stock edit](screenshots/v2-workflow-stock-editor-1280.png) · [Mobile recount](screenshots/v2-workflow-stock-editor-390.png) · [Warehouse receipt edit](screenshots/v2-workflow-warehouse-receipt-editor-390.png) |
| Frontend and configuration | ESLint, TypeScript, three Vitest tests and Vite build passed. Impeccable's changed-file detector returned no findings. The Vite build emitted the two existing upstream Zod annotation notices. Compose configuration resolved both an unset threshold and the supplied test amount. |

The initial test database installation was verified on a separate `MiniErp_Test_M2_Clean_20261127`. The final SQL regression ran there after the complete schema was present. The local browser suite used the upgraded `MiniErp_Test_V2_Browser`. Its background-read test waits for a failed network request before checking the draft and saving it. An earlier synthetic visibility event did not bubble to the query library's window listener. The corrected event passed on all three engines individually and in the full run.

## V2 milestone 1 · 26 November 2026

| Surface | Observed result |
| --- | --- |
| .NET and SQL Server | 12 unit and 47 SQL integration tests passed with zero skips on the migrated test database and on a clean V2 installation. Coverage includes repeat cancellation, linked reversal, exact COGS by SKU, legacy returns, source exceptions, current grants, cent precision, SQL deadlock and HTTP report entry points. |
| Read consistency | The cancellation test blocked a report behind a test transaction, cancelled it, verified `@@TRANCOUNT=0` on the same physical connection and read again. Stock diagnostics catch opposite line-level reservation errors even when aggregate totals match. |
| Local time and money | Posted an order across the last 100 ns before a Vietnam year boundary, at midnight and at the end of the next local day. Verified stock, audit, receipt/issue counts, per-SKU revenue, COGS and finance cutoffs. Split receipts, credits and refunds retained a one-cent receivable/payable balance. |
| Upgrade rehearsal | On `MiniErp_Test_V2_Browser`, compared the same ordered SHA-256 projections of ten business tables before and after migration 5. All matched, including 303 orders, 374 invoices, 202 payments and 474 movements. All 472 prior stock lines kept a null sales-cost snapshot. EF reported no pending model changes. |
| Browser and accessibility | One local run passed all 23 Playwright cases. Chromium ran 15 including the existing commercial flow and Warehouse screen/print price redaction. Firefox and WebKit each ran four P0 tests using real SQL and API responses. The finance reconciliation screen had zero axe violations for the configured WCAG A/AA tags in all three engines. Windows Firefox used software rendering. |
| Responsive UI | Checked stock diagnostics, finance exceptions, aging and dashboard at 320, 390, 768, 1024, 1280 and 1440 measured CSS pixels in each engine. The tests captured 72 views and checked document overflow. These [stock](screenshots/v2-p0-stock-390.png), [finance](screenshots/v2-p0-finance-1280.png) and [dashboard](screenshots/v2-p0-dashboard-1280.png) images come from the passing Chromium run. |
| Frontend | ESLint, TypeScript, 3 Vitest tests and the production Vite build passed. Rollup issued two upstream Zod annotation notices. |

The full V2 roadmap contains later milestones for draft revision, credit limits, payment correction and quotation conversion. The older test counts below refer to V1 checkpoints.

## 26 November 2026 — integrated ERP

| Check | Observed result |
| --- | --- |
| Locked install | Regenerated npm lock metadata in an empty directory after the earlier lock failed online for two missing transitive entries. Final npm ci using Node 24.11.1/npm 11.6.2 installed 325 packages with ESLint 10.15.0. NuGet locked restore succeeded for all six projects. |
| Dependency advisories | npm audit reported zero vulnerabilities. The NuGet vulnerable-package query including transitive packages reported none for all six projects with the online feed. This records feed results on the check date. |
| SQL and model | OrdersAndFinance applied on MiniErp_Test and MiniErp after a copy-only development backup. EF reported no pending model changes. A second history seed reuses stable request IDs and a completion marker. |
| C# and SQL Server | Build passed. 12 xUnit unit tests and 26 SQL Server integration tests passed. Covered competing reservations, over-receipt, replay, stale edits, multi-line rollback, posted returns/reversals, final-cent costing, multi-order allocation, competition for refunds, and customer/supplier resource scoping. |
| Reports and Excel | SQL tests reconcile revenue, profit, historical stock and receivables to source records. XLSX download/import, decimal round-trip, malformed inputs, duplicate SKU, formula rejection and atomic rollback passed. |
| Browser | 10 Playwright tests passed in a combined run with actual Chrome, API and SQL Server. Purchasing tests made two partial receipts, allocated 0.10 + 0.20 and refunded previously paid cash. Sales tests checked reservations and partial shipment. A deliberately lost response produced one order on retry. |
| Frontend | TypeScript, ESLint, 2 Vitest tests and production Vite build passed. Lazy authentication screens reduced the main JS to about 362 kB, 116 kB gzipped. Two vendor annotation notices remain. |
| UI and print | Desktop, 768, 390 and 320 px captures reviewed. Dashboard and mobile login axe checks passed. The PDF generated by Chromium was rendered and inspected as one A4 page. See [UI evidence](UI_BUSINESS_WORKSPACES.md). |
| Development data and recovery | SQL query counted exactly 100 purchase orders, 200 sales orders, 370 invoices/credits and 200 payments in the demo scope from 25 May to 25 November. Restored the pre-upgrade copy to a new MiniErp_Test_Restore database and ran CHECKDB with no errors. Restored copy had 3 migrations, 109 products and 104 movements. |
| SQL scale | On the restored copy, measured an exact SKU lookup, inventory paging and daily movement aggregation with 10,000 added products and 100,000 added ledger rows. Verified original row counts after rollback. [Measurements](SQL_PERFORMANCE.md) |
| Docker and CI | Local Docker Desktop and GitHub Actions both built and ran the Compose stack. Login, stock and dashboard reads and SPA fallback passed. GitHub Actions confirmed 12 unit, 26 SQL integration and 10 Chromium tests. [Linux run](https://github.com/tungnguyen2k5vp/Mini-ERP-system/actions/runs/45761903008) |
| Portfolio SQL | sqlcmd -b executed all 50 read-only exercises against MiniErp_Test successfully. |

Earlier checkpoints below describe their original verification state. Use [deployment](DEPLOYMENT.md) and [SQL performance](SQL_PERFORMANCE.md) for independent container, CI and performance evidence.

| Check | Result |
| --- | --- |
| SQL Server version and database creation permission | Verified via SQLCMD using Windows Authentication, SQL Server 2022 Developer 16.0.1000.6 |
| Milestone 1 EF Core migration | InitialIdentity applied on MiniErp and MiniErp_Test |
| Backend build | dotnet build MiniErp.sln --no-restore, 0 warnings and 0 errors after transitive advisory fixes |
| Backend tests | 1 unit and 3 SQL Server integration tests passed using VSTest and xUnit |
| Frontend | ESLint, TypeScript and Vite build passed. Two Vitest tests passed. |
| Chrome | 3 Playwright tests passed, with real login, bad credentials, cookie refresh, logout, user creation, mobile keyboard focus and viewport overflow checks |
| Accessibility | Axe reported no violations on mobile login for the configured WCAG A/AA tags. Screen reader behavior has no verification result. |
| Docker and GitHub Actions | Pending |

## Milestone 2

- CatalogMasterData applied in both databases. The backend built with zero warnings or errors.
- xUnit passed 1 unit and 5 integration tests. The additional tests verified typed lookup references, unique SKU conflicts, rowversion conflicts, filtering and partner policy checks.
- Vite build, TypeScript, ESLint, 2 Vitest checks and 5 Playwright checks passed. Playwright verified create, deactivate and debounced search against SQL Server, plus mobile navigation to a real customer.
- OpenAPI returned HTTP 200. SQLCMD confirmed 104 seeded products, 8 categories, 3 warehouses, 30 customers and 15 suppliers after rerunning seeding.

## Milestone 3

| Check | Result |
| --- | --- |
| SQL Server | StockLedger applied to MiniErp and MiniErp_Test. The EF model check found no pending changes. Seed repeated successfully. |
| xUnit | 12 passed, 3 unit and 9 SQL Server integration tests. |
| Stock flow | 100 received plus 50 received, then 20 issued and 10 transferred. Main warehouse 120, destination 10, total 130. The test verified average cost 120, repeat posting and linked reversal. |
| Concurrency and rollback | Two concurrent issues of 8 against available 10 produced one success and one conflict. A failing multi-line issue left the original balance, ledger and draft state intact. Stale counts were rejected. |
| Counts and adjustments | Signed adjustments, posting a physical count and cancelling a draft passed. |
| Frontend | ESLint and TypeScript passed, 2 Vitest tests passed and Vite built production assets. The build emits upstream Zod annotation warnings. |
| Browser | 7 Playwright tests passed. The inventory cases verified both transfer ledger rows and reversal, plus mobile low-stock filtering without document overflow. |
| API and SQL reporting | Readiness returned 200 and OpenAPI had 36 paths. SQLCMD executed the schema, constraints and index reports and captured a SKU index seek. |

Run the development processes before scripts/test-all.ps1 -Browser. See [performance evidence](SQL_PERFORMANCE.md) and [screenshots](screenshots/). The reservation, order-to-finance, container, CI and cross-browser checks are still pending.

## Lockfile verification at handover

- NuGet restore in locked mode and the backend build succeeded with zero warnings and errors.
- The full browser and frontend checks passed with the modules already installed. Afterward, a clean setup probe exposed a peer dependency conflict between the optional AJV 8 peer in @hookform/resolvers 5.9.2 and ESLint's AJV 6.
- After pinning @hookform/resolvers to 5.2.2, npm ci --dry-run --offline accepted the new lockfile. A clean reinstall and full frontend rerun using that lockfile remain Not Verified. The combined online setup and restart was denied, and the local npm cache does not have the 5.2.2 tarball. The development preview remains on the prior tested install.
