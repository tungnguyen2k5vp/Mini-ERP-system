# SQL Server performance

## V3 final read measurements · 29 November 2026

Measured through the running local ASP.NET Core API and SQL Server using `scripts/measure-v3-reads.ps1`, on the existing mixed demo/browser-fixture preview `MiniErp_Test_V3_Browser_20261127`. Two warmups, 20 samples/route, nearest-rank percentiles, uncompressed bytes. BI period is 29 May–29 November; no CHECKDB or browser suite ran concurrently. These are single-client local reads, not a load benchmark, production SLA or a repetition of the 100,000-product capacity test below.

| Read | p50 ms | p95 ms | Response bytes |
| --- | ---: | ---: | ---: |
| Assistant disabled status | 3.37 | 26.19 | 81 |
| Permitted knowledge documents | 5.63 | 6.31 | 7,017 |
| Own conversations, page 10 | 4.81 | 5.71 | 1,617 |
| Planning, page 25 | 61.57 | 74.50 | 14,733–14,734 |
| Sales BI, day groups/page 25 | 83.44 | 94.85 | 9,679–9,680 |
| Purchasing BI, supplier/page 25 | 78.77 | 95.57 | 14,875–14,877 |
| Warehouse BI, position/page 25 | 62.79 | 70.97 | 17,403–17,404 |

All 154 measured/warmup reads returned valid HTTP 200 and expected DTO shapes. Provider stayed disabled; no AI response latency is measured. Raw measurements: `.work/v3/g-read-performance.json`. An initial request before the restarted API was ready failed to connect; it produced no successful measurements and was rerun after startup.

During an earlier browser run, a warehouse BI request timed out while a separate restored database's CHECKDB waited on `RESOURCE_SEMAPHORE`. Separate databases still share instance resources. The unchanged failing Firefox case then passed on its own; the quiet warehouse measurements above did not reproduce the issue. Run recovery/capacity work separately from interactive verification. No speculative query/index change or timeout increase was made. Concurrent workload behavior needs its own target-specific measurement.

## V3 product lookup · 27 November 2026

Measured with the real ASP.NET Core HTTP pipeline (TestServer) and SQL Server on a fresh `MiniErp_Test_V3_Performance_20261127_2320` database. Synthetic capacity fixtures contain 10,000 then 100,000 products. Each endpoint has two warmups and 20 measured requests; response bytes are uncompressed. These are local measurements, not a network or production SLA.

| Products | API | Response bytes | p50 ms | p95 ms |
| --- | --- | ---: | ---: | ---: |
| 10,000 | Legacy full order options | 1,570,044 | 74.22 | 102.45 |
| 10,000 | Options without products | 45 | 4.69 | 8.27 |
| 10,000 | Exact SKU lookup | 248 | 6.11 | 7.16 |
| 10,000 | Name lookup, 25 results | 5,004 | 73.96 | 86.06 |
| 100,000 | Legacy full order options | 15,700,044 | 309.14 | 343.31 |
| 100,000 | Options without products | 45 | 3.28 | 5.11 |
| 100,000 | Exact SKU lookup | 248 | 2.79 | 3.09 |
| 100,000 | Name lookup, 25 results | 5,005 | 175.25 | 226.59 |

STATISTICS IO for a separate product-column projection measured 353 → 5 logical reads at 10,000 products and 3,808 → 6 at 100,000, comparing the full active catalog with the indexed exact-SKU predicate. SQL elapsed times were 62.74 → 3.07 ms and 219.14 → 0.71 ms. This projection isolates product-table work; it excludes the API's unit-name join, session and permission queries. Raw output and API summaries are in `.work/v3/capacity/results.json` and `sql-*.txt`.

The interactive forms use the bounded endpoints. Legacy array endpoints remain for contract compatibility; `/orders/options?includeProducts=false` avoids the product query completely. Name substring search preserves existing matching semantics and still scans matching data for its count. Do not add a plain Name index and claim it solves arbitrary substring search. Revisit search indexing if measured capacity exceeds the deployment's query budget.

Reproduce the opt-in capacity check with a **fresh** `MiniErp_Test_V3_Performance_*` database, `MINIERP_RUN_CAPACITY=1`, and `dotnet test backend/tests/MiniErp.IntegrationTests --filter FullyQualifiedName~ProductLookupCapacityTests`. The check refuses an existing product catalog. Normal regression runs explicitly skip this expensive check; it was run separately here. A preliminary run returned HTTP 409 at 100,000 products; the final measured run completed every endpoint without fallback or retry. The preliminary logs are retained. Browser lookup includes 350 ms debounce; a before/after browser latency distribution at both dataset sizes has not been measured.

## V2 stock reconciliation on the seeded test database

A browser request waited 30,042 ms and returned 409. SQL Server DMVs showed `RESOURCE_SEMAPHORE` with `blocking_session_id=0`. The optimizer expanded the same linked-fulfillment aggregate at three references. Materializing it once into a temporary table indexed by order and product kept the comparisons in the same serializable read transaction.

The corrected query received a 5,248 KB memory grant with zero observed grant wait. Representative HTTP reads completed in 158 ms on first use and 28–44 ms on subsequent requests. Cancellation during an independent lock test released the transaction and the same physical connection could read again. These observations cover the local seeded database. The larger V2 benchmark belongs to milestone 8.

## 26 November 2026, restored development copy

Ran `database/performance/scale-restore.sql` against a fresh SQL Server Developer restore. Within one transaction it added 10,000 catalog products, 10,000 warehouse positions, 100,000 posted receipt lines and 100,000 signed ledger movements. The measured ledger contained 100,104 rows.

| Query | Reads and execution time on this run |
| --- | --- |
| Exact SKU lookup | Products 4 logical reads, 1 ms elapsed. |
| Inventory procedure, literal substring, 15-row page | Each result set read Products 249, Balances 137 and Lookups 2 pages. Total procedure elapsed 148 ms including compilation, with 125 ms CPU. |
| Net movements grouped by date across seven days | Movements 1,418 logical reads, zero physical reads, 65 ms elapsed and 63 ms CPU. Seven of the ten inserted dates matched. |

The exact key seek stays selective; the substring-filtered count and page each scan matching candidates. The period query aggregated most of the synthetic history, for which a scan was expected. These are single local observations with warm pages, not latency percentiles. The script validated original counts after rollback (109 products, 97 balances, 104 movements). SQL identity sequences can advance on a rolled-back insert, hence the required disposable restore prefix.

## Original catalog checkpoint

Ran database/performance/catalog-and-inventory.sql on MiniErp with SQLCMD, using STATISTICS IO, STATISTICS TIME and SHOWPLAN_TEXT.

| Query | Observed logical reads | Observed plan or shape |
| --- | --- | --- |
| Product detail by exact demo SKU | Products 4 | Seek on IX_Products_Sku followed by key lookup on PK_Products for Name. |
| Inventory report filtered to VP-01, page of 15 | Per result set, Products 192, Balances 7, Lookups 2 | Count and paged results each join existing balance rows to products and warehouses. |

The inventory sample had 96 opening positions before browser transfers. These are measurements on the demo and SQL Server 2022 Developer instance. CHARINDEX treats the search as a literal substring and cannot use an ordinary index seek for that predicate. The order by SKU and unique keys gives deterministic OFFSET/FETCH on unchanged data. Review read amplification on a larger dataset before expanding the indexes.

The movement index by warehouse, product and descending ID supports reversal checks. The unique request and movement indexes protect write invariants. The scripts in database/scripts list the applied columns, constraints and indexes.

~~~powershell
sqlcmd -S lpc:localhost -E -C -d MiniErp -b -i database/performance/catalog-and-inventory.sql
~~~
