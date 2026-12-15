# API

## MES and quality

`/api/v1/mes` adds serial production orders, station results, atomic CSV import, event recovery by UUID, serial history and period quality reports. Every route requires `Mes.View`; commands and station writes add their dedicated grants. [Complete API contract](MES_API.md) · [Role guide](MES_GUIDE.md) · [Verification](MES_VERIFICATION.md)

## V3 assistant

All routes use `/api/v1/assistant` and an active bearer session. Responses use `Cache-Control: no-store`. [Assistant design and verification](V3_MILESTONE_F.md) · [Permissions](API_PERMISSION_MATRIX.md)

| Route | Contract |
| --- | --- |
| `GET /status` | `{enabled,configured,modes}` lists `knowledge`, `business`, and `inventory`. The provider defaults to disabled. |
| `GET /knowledge`, `GET /knowledge/{docId}/{sectionId}` | List the permitted curated sections or read one by its registered ID. `GET /sources/{sourceId}` accepts the same registered ID in `docId.sectionId` form. Live report sources link to their existing permission-checked screens. |
| `GET /conversations`, `POST /conversations` | Page the current account’s conversations or create one with `{mode}`. Creation returns 201 and a fixed mode/date title. |
| `GET /conversations/{id}` | `{conversation,turns}` includes a newest-first turn page. Both list routes use `page` and `pageSize` up to 100. |
| `POST /conversations/{id}/turns` | `{requestId,question,intent?,from?,to?,warehouseId?,productId?,partnerId?}` accepts questions 2–1,000 characters long after trimming. The same normalized input and request ID replay the turn. A different input with that ID returns `409 assistant_request_conflict`. |
| `GET /conversations/{id}/turns/{turnId}`, `GET /conversations/{id}/requests/{requestId}` | Retrieve the current turn state by persisted turn ID or recover it using the client request ID. |
| `POST /conversations/{id}/turns/{turnId}/stop` | Bodyless stop of a pending or running turn. Repeating it returns the saved state. |
| `PUT /conversations/{id}/turns/{turnId}/feedback` | `{vote: 1|-1|null}` for a completed visible answer. Null clears the vote. |

Knowledge accepts a registered `workflow.<section>` or searches permitted sections. Business accepts `revenue`, `revenue-comparison`, `top-products`, `aging`, `late-purchases`, and `open-orders`. Inventory accepts `shortages`, `overstock`, `warehouse-comparison`, `movements`, `slow-stock`, and `reconciliation`. Unsupported intents or filter combinations return 400. Dates use Vietnam calendar days. Omit filters unrelated to the selected intent.

Turn statuses are `pending`, `running`, `completed`, `stopped`, `failed`, and `unknown`. `provider_disabled` and `insufficient_evidence` can return permitted evidence without an AI answer. Running turns block a second request in the same conversation with `409 assistant_active`. Quota rejection is `429 assistant_quota`. Confirm a lost response through the request-ID read. An expired or stopped dispatch retains its recorded state and will not be sent again by replay.

Evidence carries a title, period, cutoff, assumptions, typed values, and source IDs. Provider explanations are plain text and cite the server’s source IDs. Missing or foreign conversations/turns return 404. If a source grant is withdrawn, a saved turn has `hidden: true` and its question, evidence, answer, citations and vote are null.

## V3 BI

`GET /reports/bi/{sales|purchasing|warehouse}`, `/sources`, `/workbook` share `from`, `to`, `warehouseId`, `partnerId`, `productId`, `categoryId`, `group`, `grain`, `search`. Sources also accept group `key`; ordinary pages use `page/pageSize`, maximum 100. Exports include every filtered group up to 5,000 rows; greater scope returns `bi_export_limit`. Report metadata supplies definitions, current assumptions and `asOfUtc`. Sales groups: time/customer/product/category/responsible; time grains day/month/quarter/year. Purchasing supplier and warehouse position are fixed groups. [KPI rules and evidence](V3_MILESTONE_E.md).

`GET /reports/workspace` is a separate operational warehouse dashboard for Inventory.View + Inventory.Post. It does not grant access to Reports.View routes or return sales, finance or administration metrics from other grants.

## V3 warehouse

Stock/fulfillment lines accept optional `lots: [{lotCode,quantity,manufactureDate?,expiryDate?}]`, always in base quantities. Stock inputs also accept `barcode` to revalidate a scanned product/unit/factor while saving. Omitted fields retain the old contract. [Rules, ceilings and verification](V3_MILESTONE_D.md).

| D route (under /api/v1) | Contract |
| --- | --- |
| `GET /products/{productId}/barcodes` | Registered codes and frozen unit factors; no prices. |
| `PUT /products/{productId}/barcodes` | `{code,unitId,isActive,version?}`; registration or versioned status change. Codes cannot be reassigned. |
| `POST /barcodes/scan` | `{code,context}`; catalog/inventory/purchase/sales. Exact match; rejects retired products/units/codes and stale package factors. |
| `GET /inventory/lot-tracking/{productId}` | Optional tracking status. |
| `PUT /inventory/lot-tracking/{productId}` | Bodyless, idempotent one-way activation after zero-position/open-document checks. |
| `GET /inventory/lots` | `lotId`, `warehouseId`, `productId`, `search`, `expiryState`, `untilDate`, `positiveOnly`, `page`, `pageSize`; coherent live balances and Vietnam expiry date. |
| `GET /inventory/lots/{lotId}/movements` | Paged signed movements, optional warehouse filter, source documents; no valuation. |

## V3 planning and unit conversion

| Route | Contract |
| --- | --- |
| `GET /inventory/planning`, `GET /inventory/planning/options` | Paged positions filtered by warehouse, product, category, supplier, search and shortage state. Options contain inventory-facing names and active status. `untilDate` is an inclusive horizon up to 365 days from the Vietnam business date. |
| `GET /inventory/planning/{warehouseId}/{productId}` | One position, policy and paged source orders. Confirmed receipts and proposal coverage are separate. |
| `PUT /inventory/planning/{warehouseId}/{productId}/policy` | Base-quantity thresholds, lead days, minimum order and purchase multiple, preferred supplier, active status and rowversion for updates. |
| `POST /inventory/planning/purchase-drafts` | Request ID, horizon, and up to 50 selected keys with expected policy version and recommendation quantity. Revalidates and creates draft POs atomically. Response includes the saved order IDs and numbers. |
| `GET /products/{id}/units`, `PUT /products/{id}/units/{unitId}` | Read base/alternate choices or save `{factor,isActive,version}` for one alternate mapping. Existing mappings require their version. |

Order, stock and quotation inputs accept the optional selected unit. Inventory stores base quantities and preserves selected quantities, factors and applicable price snapshots. [Planning and conversion rules](V3_MILESTONE_C.md)

## V3 quotations and pricing

All routes below use `/api/v1`. [Business rules, transitions, snapshots and limits](V3_MILESTONE_B.md).

| Route | Contract |
| --- | --- |
| `GET /quotations?search=&page=1&pageSize=20`, `GET /quotations/{id}` | Paged list; detail includes monetary/product/unit/price-source snapshots and attributed history. |
| `POST /quotations`, `PUT /quotations/{id}` | RequestId, customer/warehouse, IssueDate/ValidUntil, delivery/payment/commercial terms, line/document discounts. PUT requires Version. Line UnitPrice null/omitted means automatic; explicit different price needs override. RefreshPrice explicitly refreshes a retained line. |
| `POST /quotations/preview` | Lines/discounts, CustomerId, IssueDate, optional QuotationId/Version. Returns `{totals,lines}` with applied/reference prices, unit, source and PricingToken. Save may send ExpectedUnitPrice/ExpectedUnitId/ExpectedPricingToken; mismatch returns `409 pricing_changed`. |
| `POST /quotations/{id}/{submit,approve,reject,request-revision,mark-sent,accept,cancel,convert}` | Version/Reason. Conversion returns the linked draft OrderDetail, including on exact retry or a competing conversion. |
| `POST /quotations/{id}/copy` | RequestId/Version; creates a new draft at current automatic prices, same operation retries return that draft. |
| `GET /pricing/price-lists?search=&page=1&pageSize=20`, `GET /pricing/price-lists/{id:guid}` | Paged headers; detail `{priceList,rows}`. Rows have ProductId/UnitId/MinimumQuantity/UnitPrice. |
| `POST /pricing/price-lists`, `PUT /pricing/price-lists/{id:guid}` | RequestId, Code/Name/IsActive, ValidFrom/ValidUntil, Priority, optional CustomerId or CustomerGroupId, up to 20 rows; PUT includes Version. |
| `GET /pricing/groups?search=&includedId=&page=1&pageSize=20` | Paged metadata without membership; includedId provides a bounded exact lookup including inactive groups. |
| `GET /pricing/groups/{id:guid}`, `POST /pricing/groups`, `PUT /pricing/groups/{id:guid}` | Management-only detail/write: Code/Name/IsActive, up to 30 CustomerIds, RequestId and current Version on PUT. |
| `POST /pricing/resolve` | CustomerId, Date, 1–50 distinct `{productId,quantity}` lines; returns applicable reference price/unit/source, never purchase price. |

SQL rowversions serialize as Base64 strings. Create request IDs are stable per normalized input; conflicting reuse returns 409. Stale edits return `409 stale_version`; failed writes leave old rows/audit unchanged. No hard-delete route exists. Sales-kind options/product search also allow `Pricing.Manage`; existing purchase-price projection is retained.

## V3 lookup and audit additions

- `GET /api/v1/orders/product-search?kind=1|2&search=&page=1&pageSize=25&categoryId=&includedId=`: uses the corresponding order View/Create grant. Exact SKU precedes prefix/name search; active results by default, optional single inactive selection by ID. Returns `Page<ProductChoice>` with unit name and permission-projected purchase price.
- `GET /api/v1/inventory/product-search`: the same bounded contract under Inventory.View. Procurement/catalog entry grants govern purchase-price visibility, preserving the existing policy.
- Search accepts up to 120 characters and 50 rows per page, defaulting to page 1 with 25 rows. The separate barcode endpoint accepts exact scans for a declared context.
- `GET /api/v1/orders/options?includeProducts=false&kind=1|2` preserves the original response shape with an empty Products array and skips that query. The browser list and editor use this form. The original default and `/inventory/product-options` remain compatibility endpoints; full order options emit `Deprecation: true`. Migrate external clients before removing these array contracts in a future API version.
- `GET /api/v1/audit` adds optional `actor` (display-name substring) and `entity` filters. Rows add Before/After JSON, ChangedFields JSON array, Reason, RequestId and permission-checked SourceHref. System.Audit is required; it does not bypass financial or catalog permissions. Historic rows with no structured field data remain readable as event metadata.

Audit RequestId is the HTTP TraceIdentifier; document retry IDs remain on their original entities. Migration `20261127153550_StructuredAudit` adds nullable metadata and widens text columns without rewriting history.

## V2 milestone 1

| Read | Contract |
| --- | --- |
| `GET /reports/stock/reconciliation` | Current exceptions by warehouse and SKU. Optional `warehouseId`, `productId`, `page`, `pageSize`. Returns ledger quantity, on-hand, recorded reservations, remaining commitment, inconsistent line count and balance presence. An empty page with total zero is a clean scope. |
| `GET /finance/reconciliation/exceptions` | Optional `asOfDate` or `asOf`, `orderId`, `direction`, `page`, `pageSize`. Returns individual source, allocation, refund and authorized cost exceptions, including expected/actual values or references, source IDs and cutoff metadata. |
| `GET /finance/aging` and `/finance/reconciliation` | `asOfDate=YYYY-MM-DD` includes the full Vietnam calendar day. Exact `asOf=...Z` remains inclusive at 100 ns precision. Supplying both returns 400. |
| `GET /reports/dashboard`, `/reports/stock`, `/audit` | Date filters are inclusive local calendar dates, converted to an inclusive UTC start and exclusive UTC end. The dashboard exposes `stockSkuCount` and daily `receiptCount` / `issueCount`; these count original posted receipt/issue documents, including ones subsequently corrected. Transfers, counts, adjustments and reversal documents are excluded from those counts. |

The permissions matrix covers record access, purchase prices, cost, export cells and restricted sorts. [API permissions](API_PERMISSION_MATRIX.md)

Base URL is http://127.0.0.1:5168/api/v1 in local development. OpenAPI is available at [openapi/v1.json](http://127.0.0.1:5168/openapi/v1.json). Use the Vite origin on port 5186 for browser requests. The live and readiness endpoints are /health/live and /health/ready.

| Method and route | Behavior |
| --- | --- |
| POST /auth/login | Validates credentials and creates a session. |
| POST /auth/refresh | Rotates the current refresh token and returns a new JWT. |
| POST /auth/logout | Revokes the current session and clears the cookie. |
| GET /auth/me | Returns the authenticated profile, roles and grants. |
| POST /auth/change-password | Validates the current password and ends existing sessions. |
| GET, POST /users | Searches/paginates users or creates an account. |
| GET, PUT /users/{id} | Reads a user profile or updates role and lock state. |
| GET /roles and /permissions | Returns roles or available permission codes. |
| PUT /roles/{name} | Replaces assignable grants using the role version. |

Cookie-backed POSTs require X-MiniErp-Session equal to 1 and Origin equal to Auth__PublicOrigin. Protected calls carry Authorization: Bearer TOKEN. API errors use Problem Details and X-Correlation-ID. Use the version from the latest response for writes. User paging accepts search, page and pageSize.

See [HTTP requests](../backend/MiniErp.http).

## Commercial documents

| Relative route | Contract and authorization |
| --- | --- |
| GET /orders and /orders/options | `kind=1` for purchase, `kind=2` for sales. Lists accept partner, status, search, sort, pagination and `onlyOverdue=true` (approved/partial orders whose expected date precedes today in Vietnam). Options belong to the selected module. |
| POST /orders | Create a draft with a UUID requestId, kind, partnerId, warehouseId, optional expectedDate (`YYYY-MM-DD`) and lines containing productId, quantity and unitPrice. Requires the corresponding Create grant. |
| GET /orders/{id} | Reads the actual order kind and enforces its View policy. Returns the version, expectedDate/isOverdue, lines, linked fulfillments, history and canApprove. |
| PUT /orders/{id} | Body: version, partnerId, warehouseId, note, expectedDate, lines. Kind is immutable. Only draft/returned-for-revision orders can be edited; a real edit returns the order to draft. |
| POST /orders/{id}/submit, /approve, /cancel, /reject, /return-for-revision | Body: version and optional reason. Cancel/reject/return-for-revision require a nonblank reason (maximum 300 characters). Approval reserves sales quantities; cancellation releases the unshipped remainder without undoing existing fulfillment/invoices. |
| POST /orders/{id}/fulfill | Send requestId, isReturn and product/quantity lines. Requires the order module's View and Inventory.Post. Returns linked stock and invoicing results through the detail APIs. |
| POST /orders/{id}/fulfillments/{fulfillmentId}/reverse | Links the inverse operation to the source. A newer position movement can prevent reversal. |
| GET /finance/invoices, /finance/payments, /finance/options | Finance.View. Filter by partner/direction. Use invoiceId to follow an exact invoice. |
| POST /finance/payments | Finance.Post plus Finance.View. Send requestId, partnerId, direction, isRefund, paymentMethodId, amount and an array of invoiceId/amount allocations. |
| GET /finance/aging and /finance/reconciliation | Historical asOf is an ISO timestamp with UTC Z. Receivable direction is 1, payable is 2. |
| GET /reports/dashboard and /reports/stock | Date filters from/to are inclusive Vietnam calendar dates. Metric visibility follows current permissions. Stock reports reconstruct opening, inflow, outflow and closing and accept warehouseId and filter (all, low, slow). |
| GET /search and /audit | Search only returns accessible records. Audit requires System.Audit and supports date filtering and pagination. |
| GET or POST /catalog/products/workbook | Download an XLSX with Export, or upload multipart field file with Create. Both require Catalog.View. The import creates a whole batch or returns a validation error. |

A successful retry of an unchanged fulfillment or payment returns the existing result. A reused key carrying different input is rejected. Distinct request IDs represent distinct business operations. [Financial settlement](FINANCE.md)

## Catalog

Use GET and POST on /products, /categories, /units, /warehouses, /payment-methods, /customers and /suppliers. GET and PUT on each ID address the detail. Assign active status with PUT and the current version. List filters include search, active, page, pageSize, sort and descending. Products also accept categoryId.

Tạo khách hàng bằng `Catalog.Create` được đặt hạn mức ban đầu (0 là không giới hạn) và ghi nhật ký riêng. PUT khách hàng cần `Catalog.Update`; nếu hạn mức khác giá trị đang lưu, phải có thêm `Finance.ChangeCreditLimit`, kể cả tăng, giảm hoặc đặt về 0. Có thể sửa tên/liên hệ với đúng hạn mức hiện tại mà không cần quyền này. Phiên bản cũ trả 409; thiếu quyền thay hạn mức trả 403 trước khi sửa bất kỳ trường nào. Sự kiện `SetInitialCreditLimit`/`ChangeCreditLimit` ghi tác giả và giá trị trước/sau trong cùng giao dịch.

## Inventory

| Method and route | Behavior |
| --- | --- |
| GET /inventory/balances | Paged report with warehouseId, productId, search and lowOnly filters. |
| GET /inventory/history | Paged posted movements with warehouseId or productId filters. |
| GET /inventory/documents | Paged stock documents by kind, status or warehouse. |
| GET /inventory/documents/{id} | Header (including document.version), current line snapshots and history. |
| POST /inventory/documents | Creates or safely replays a draft by requestId. Kind is 1 receipt, 2 issue, 3 transfer, 4 adjustment or 5 count. |
| PUT /inventory/documents/{id} | Body: version, warehouseId, destinationId, note, lines; optional recount (default false). Only drafts are editable; kind is immutable. Count edits require recount=true to confirm fresh counts. |
| POST /inventory/documents/{id}/post | Body: {version}. Posts draft, ledger, balances and audit atomically. Legacy empty bodies are accepted only for never-edited documents; edited drafts require version. |
| POST /inventory/documents/{id}/cancel | Body: {version, reason}; nonblank reason, maximum 300 characters. Cancels only drafts. |
| POST /inventory/documents/{id}/reverse | Adds one linked inverse document when every affected position still has the original as its latest movement. |

Inventory view and post actions are enforced by policy. A stock conflict returns HTTP 409 and a machine-readable error code.

## Draft concurrency and history

Versions are base64 SQL rowversions. Stale writes return 409; invalid inputs return 400 and missing grants return 403. Order transitions follow draft -> pending approval -> approved, rejected or returned for revision. Returned orders must be edited before resubmission. Rejected orders are terminal. Cancellation also permits pending, approved and partially fulfilled orders; existing posted facts stay immutable.

Approval requires the module Approve grant. Without `Orders.SelfApprove`, the actor cannot be the creator, latest editor or latest submitter; a missing legacy creator also requires this explicit override. Optional `Orders__ApprovalThresholdVnd` applies to rounded line totals: totals at or above it additionally require `Orders.ApproveAboveLimit`. An absent threshold disables this amount gate. `canApprove` is advisory; the server rechecks during the locked transition.

Identical create retries use the original normalized payload fingerprint even after draft edits, including migrated drafts whose fingerprint is frozen before their first edit. Order transitions retry only when the latest successful event matches action, original input version, actor and normalized reason. Stock versioned post/cancel retries match the original token and actor (cancel also matches reason); they do not duplicate ledger or audit entries. A different intent conflicts. Draft PUT does not provide lost-response replay: reload after an uncertain response before another edit.

Both detail APIs return `history: [{action, atUtc, actorId, actorName, reason}]` from successful audit events, ordered by event ID. Unknown historical actors remain null; actorName is the current account display name. History records actions and reasons, not prior draft contents or a restore facility. Details read a coherent document/lines/history view.

Stock edit costs require `Reports.Sensitive` for explicit values. Omitted/null cost retains a retained product's stored cost. A restricted editor adding a new receipt product omits cost and receives the server's current purchase-price snapshot; replacing a product does not carry the removed product's cost. Other omitted costs retain existing posting defaults. Response costs stay null without valuation permission. Creation retains its existing explicit receipt-cost requirement.

## V2 milestone 3: tín dụng và điều chỉnh thanh toán

| Route | Hợp đồng |
| --- | --- |
| `GET /orders/{id}/credit-exposure` | Mức sử dụng tín dụng hiện tại của đơn bán; cần `Sales.Approve` hoặc đồng thời `Finance.View` và `Sales.View`. |
| `GET /finance/credit-exposure/{partnerId}` | Khách hàng hiện tại; cần `Finance.View`. Trả `creditLimit`, `outstanding`, `unbilled`, `used`, `available`, `orderAmount`, `projected`, `requiresOverride`. Đây không phải số liệu lịch sử theo ngày sao kê. |
| `GET /finance/statement` | Bắt buộc `partnerId`; nhận `asOfDate` hoặc `asOf` UTC, không đồng thời; `page`, `pageSize`. Cần `Finance.View`. |
| `POST /finance/payments/{id}/reverse` | `{requestId, reason}`; cần `Finance.View`, `Finance.Post`, `Finance.Reverse`. Trả phiếu gốc cùng `reversal: {id, requestId, postedAtUtc, reason}`; không sửa số tiền hoặc phân bổ gốc. |

Sao kê trả `items`, `pageNumber`, `pageSize`, `total`, `cutoff`, `partnerName`, `direction`, `closingBalance`, `overdue`. Mỗi dòng có `kind` (`Invoice`, `Credit`, `Payment`, `Refund`, `PaymentReversal`, `RefundReversal`), `sourceId`, `orderId`, `orderNumber`, `invoiceId`, `paymentId`, `atUtc`, `dueAtUtc`, `amount`, `outstanding`, `isOverdue`. Một phiếu thu/chi phân bổ nhiều hóa đơn có nhiều dòng, mỗi dòng theo đúng phần phân bổ. Số tiền có dấu theo tác động lên công nợ; `outstanding` là dư nợ hóa đơn ghi nợ tại mốc chốt, không áp dụng cho dòng tiền. Bù trừ theo hóa đơn cũ nhất trong cùng đơn và chiều công nợ. Tổng chốt và quá hạn tính trên toàn bộ dữ liệu tại mốc chốt, không chỉ trang đang xem.

Hạn mức bằng 0 nghĩa là không giới hạn (`available=null`). Chỉ `projected > creditLimit` cần `Sales.OverrideCreditLimit` và lý do; bằng hạn mức vẫn được duyệt theo các điều kiện khác. Ghi đè tín dụng không thay thế `Sales.Approve`, tách biệt với ngưỡng duyệt theo số tiền. Đảo thanh toán là đảo toàn bộ một lần, thời điểm không trước phiếu gốc. Lặp đúng requestId/lý do/người thực hiện trả lần đảo cũ; yêu cầu khác trả 409. Nếu tiền hoàn còn lại vượt tiền thực còn lại của bất kỳ đơn liên quan, phải đảo phiếu hoàn phụ thuộc trước. Không tự động đảo dây chuyền; phiếu sai nguồn/phân bổ cần đối soát trước khi sửa.
