# API permissions

## MES

All MES routes use an active session and require `Mes.View`. The table lists additional grants for routes under `/api/v1/mes`.

| Method and resource | Additional grants |
| --- | --- |
| GET `/options`, `/products`, `/orders`, `/orders/{id}` | Product lookup returns identity and unit fields. `/products?includeInactive=true` additionally requires `Mes.Quality`. |
| GET `/serials/{id}`, `/events`, `/events/{id}`, `/orders/{id}/events/sample.csv` | `Mes.View` is sufficient. Event and serial lookup IDs are UUIDs. |
| POST `/orders`, `/orders/{id}/release`, `/orders/{id}/cancel` | `Mes.Manage`. |
| POST `/orders/{id}/events`, `/orders/{id}/events/batch`, `/orders/{id}/events/csv` | `Mes.Record` for assembly and packaging. `Mes.Inspect` for inspection. The server checks every row against current grants before committing a batch. |
| GET `/quality` | `Mes.Quality`. |

| Default role | MES grants |
| --- | --- |
| Production Planner | `Mes.View`, `Mes.Manage`, `Mes.Quality` |
| Production Operator | `Mes.View`, `Mes.Record` |
| Quality Inspector | `Mes.View`, `Mes.Inspect`, `Mes.Quality` |
| Administrator | All five MES grants through the administrator policy. |

Reading MES audit values and source links requires both `System.Audit` and `Mes.View`. The existing audit policy governs row metadata. [MES operator guide](MES_GUIDE.md)

## V3 F

The assistant uses an active bearer session. Conversation list, detail, replay, request lookup, stop and feedback belong to the current account. Foreign IDs return 404. Knowledge sources and saved turn contents recheck current permissions, including on an existing token. Withdrawing any contributing grant hides the question, answer, citations, evidence table and vote. The fixed mode/date title remains visible to the owner.

| Assistant evidence | Grants |
| --- | --- |
| Knowledge sections | Sales and approvals use `Sales.View`. Purchasing uses `Purchasing.View`. Inventory, planning and lots use `Inventory.View`. Finance uses `Finance.View`. Units and barcodes use `Catalog.View`. Reports use `Reports.View`. Account administration uses `System.Users`. |
| Revenue, period comparison, top products | `Reports.View` + `Sales.View` + `Reports.Sensitive` |
| Receivable aging | `Finance.View` |
| Late purchases, open orders | `Purchasing.View` for late purchases. Open orders use `Sales.View` for sales or `Purchasing.View` for purchase orders. |
| Inventory shortage, overstock, same-SKU warehouse comparison | `Inventory.View` |
| Inventory movements, slow-moving stock, stock reconciliation | `Inventory.View` + `Reports.View` |

The same grants apply with the provider disabled. Financial evidence is selected by the server before it can enter a response or provider request. [Assistant HTTP contract](API_DOCUMENTATION.md)

## V3 E

BI reports, sources and workbooks require `Reports.View` and the section grant (`Sales.View`, `Purchasing.View`, or `Inventory.View`). Sales book values follow sales visibility. Recognized sales revenue, COGS and profit require `Reports.Sensitive`. Purchasing book and recognized purchase values require `Reports.Sensitive`. Cash and payable balances use `Finance.View`. Historical payable evidence follows the same grant and supplier scope. Warehouse carrying values require `Reports.Sensitive`. Sales COGS and turnover also require `Sales.View`. Restricted metrics, columns and source amounts are removed before export. The operational warehouse workspace requires `Inventory.View` + `Inventory.Post` and returns inventory measures only.

## V3 D

Barcode registry GET requires `Catalog.View` or `Catalog.Update`; PUT requires `Catalog.Update`. Scan accepts only the grants for its declared module context. Lot balances/trace need `Inventory.View`; tracking status needs `Inventory.View` or `Inventory.Post`; activation needs both `Catalog.Update` and `Inventory.Post`. Existing stock/fulfillment permissions protect allocations and posting. Standalone lookup/lot responses contain no prices or costs. [D contracts](V3_MILESTONE_D.md).

## V3 C

Planning reads, options and order-source facts require `Inventory.View`. Policy save also requires `Inventory.Plan`. Creating proposed draft POs additionally requires `Purchasing.Create`. Planning payloads omit purchase prices and totals. Planning audit values require `Inventory.View` alongside `System.Audit`.

Alternate-unit reads accept any of `Catalog.View`, `Catalog.Update`, `Inventory.View`, `Sales.View`, `Sales.Create`, `Purchasing.View`, `Purchasing.Create`, or `Pricing.Manage`. Changing a mapping requires `Catalog.Update`. The choices carry unit names and factors. [C rules and tests](V3_MILESTONE_C.md)

## V3 B

Quotation list/detail require `Sales.View`; create/edit/preview/submit/mark-sent/accept require `Sales.Create`; approve/reject/request-revision require `Sales.Approve`; cancel requires `Sales.Cancel`; conversion/copy require both Sales.Create and Sales.View. Preview using an existing quotation also requires Sales.View. Approval keeps `Orders.SelfApprove`/`Orders.ApproveAboveLimit` gates. `Pricing.OverridePrice` controls new manual changes and `Pricing.ApproveDiscount` plus a reason controls effective explicit discounts above 10%.

Price-list reads and group metadata require Sales.View **or** Pricing.Manage. Every pricing/group/membership write and membership detail require Pricing.Manage. Resolve requires Sales.View **or** Sales.Create. Sales-kind order metadata/lookup additionally support Pricing.Manage, without purchase-price disclosure. New grants are independently assignable, admin-only by default. Audit still requires System.Audit; quotation values need Sales.View, price-list values need Sales.View/Pricing.Manage, member IDs need Pricing.Manage. [Rules and actual tests](V3_MILESTONE_B.md).

V3 `/orders/product-search?kind=1|2` requires the corresponding View/Create grant; inventory lookup requires Inventory.View. Purchase prices retain FinancialFields projection. `/audit` requires System.Audit; catalog Before/After also requires Catalog.View, purchasePrice requires CatalogPrices grants, creditLimit requires Finance.View/Sales.Approve/Finance.ChangeCreditLimit, and source links require source View. [Contracts](API_DOCUMENTATION.md) · [Checks](V3_MILESTONE_A.md)

## Routes

Routes below share the `/api/v1` prefix. For order routes, `Kind` means the permission prefix `Purchasing` or `Sales`. The server resolves the kind from the stored order for routes with an ID.

ID routes return `404 order_missing` for an absent order or an order outside the caller’s module access. When the order is visible and the action grant is missing, the response is 403. Explicit action grants continue to authorize their matching action for custom roles with limited read access.

| Method and resource | Access |
| --- | --- |
| POST `/auth/login`, `/auth/refresh`, `/auth/logout` | First-party origin and session header. Login and session operations are rate limited. |
| GET `/auth/me`, POST `/auth/change-password` | Active session belonging to the user. Password changes also require the first-party request check. |
| GET / POST `/users`, GET / PUT `/users/{id}` | `System.Users` |
| GET `/roles`, PUT `/roles/{name}`, GET `/permissions` | `System.Roles` |
| Products, categories, units, warehouses, payment-methods, customers and suppliers | GET list and detail requires `Catalog.View`. GET options for the four lookup resources requires the same grant. POST requires `Catalog.Create`. PUT by ID requires `Catalog.Update`. |
| GET / POST `/catalog/products/workbook` | `Catalog.View` plus `Catalog.Export` for download or `Catalog.Create` for upload |
| GET `/inventory/balances`, `/inventory/history`, `/inventory/product-options`, `/inventory/documents`, `/inventory/documents/{id}` | `Inventory.View` |
| POST `/inventory/documents`, PUT `/inventory/documents/{id}` and POST `/inventory/documents/{id}/{post,cancel,reverse}` | `Inventory.View` and `Inventory.Post` |
| GET `/orders/options`, GET `/orders` and `/orders/{id}` | Options allow `Kind.View` or `Kind.Create`. List/detail require `Kind.View`. Sorting by purchase total also requires purchase-price visibility. |
| POST `/orders`, PUT `/orders/{id}`, POST `/orders/{id}/{submit,approve,cancel,reject,return-for-revision}` | Create/edit/submit require `Kind.Create`; approve/reject/return-for-revision require `Kind.Approve`; cancel requires `Kind.Cancel`. Approval additionally enforces maker separation and the optional inclusive amount threshold. |
| POST `/orders/{id}/fulfill`, `/orders/{id}/fulfillments/{fulfillmentId}/reverse` | `Kind.View` and `Inventory.Post`. The fulfillment must belong to the given order. |
| GET `/finance/invoices`, `/finance/options`, `/finance/payments`, `/finance/aging`, `/finance/reconciliation`, `/finance/reconciliation/exceptions` | `Finance.View`. Cost discrepancies require `Reports.Sensitive` for inclusion in either the rows or the count. |
| POST `/finance/payments` | `Finance.View` and `Finance.Post` |
| GET `/reports/dashboard`, `/reports/stock`, `/reports/stock/reconciliation` | `Reports.View`. Both stock endpoints also require `Inventory.View`. Dashboard subsets follow current operational grants. |
| GET `/search`, `/audit` | Search requires an active session and filters each result type by grant. Audit requires `System.Audit`. |

Outside the API prefix, `/health/live` and `/health/ready` expose health status. The application maps its OpenAPI document only in Development.

## Field rules

Field projection reuses the commercial and valuation grants. Endpoint access and field access are separate: a role may read quantities and references without receiving historical financial fields. Hidden response fields are JSON `null`, never zero. The browser shows `—`, including printed documents. Entity snapshots and posting calculations are unchanged.

| Surface | Endpoint access | Financial fields |
| --- | --- | --- |
| Catalog product list/detail | `Catalog.View` | Purchase price requires `Reports.Sensitive`, `Purchasing.Create`, `Purchasing.Approve`, `Catalog.Create` or `Catalog.Update`. Sale list price remains catalog data. |
| Catalog create/update response | `Catalog.Create` / `Catalog.Update` | These grants include catalog price entry and visibility. The editor refuses to load a redacted price into an update form. Writes retain the existing validation and concurrency checks. |
| Product workbook export | `Catalog.View` + `Catalog.Export` | Same purchase-price rule as catalog JSON. Unauthorized purchase-price cells are blank. The workbook preserves headers; blank prices are not fabricated zero values. |
| Product workbook import | `Catalog.View` + `Catalog.Create` | Price entry is authorized by catalog creation. Import validation is unchanged. |
| Inventory balances | `Inventory.View` | `AverageCost` requires `Reports.Sensitive`. Quantities, thresholds and availability remain visible. |
| Inventory movement history | `Inventory.View` | `UnitCost` requires `Reports.Sensitive`. Signed quantities remain visible. |
| Stock document read/create/edit/post/cancel/reverse responses | `Inventory.View`; writes also `Inventory.Post` | Line `UnitCost` and `EnteredUnitCost` require `Reports.Sensitive` in responses. Creation retains explicit receipt-cost input. On edit, explicit costs require `Reports.Sensitive`; omitted/null retained-product costs are preserved and new restricted receipt products use their own server purchase-price snapshot. |
| Inventory product options | `Inventory.View` | Catalog purchase-price rule. A hidden suggestion remains null. On receipt creation the existing cost-entry rule applies; on restricted receipt edits the server supplies new-product cost. |
| Purchase order list/detail/print and mutation responses | Existing kind-specific endpoint grants | `Total`, line `UnitPrice`/`EnteredUnitPrice`, commercial amounts and fulfillment `Amount` require `Reports.Sensitive`, `Purchasing.Create` or `Purchasing.Approve`. Plain `Purchasing.View` permits logistics quantities and status. |
| Order product options | Kind-specific View or Create grant | Purchase-price suggestions require `Reports.Sensitive`, `Purchasing.Create` or `Purchasing.Approve`. |
| Sales order list/detail/print | `Sales.View` (creation retains `Sales.Create`) | Contract sale prices, totals and fulfillment amounts remain visible. Warehouse staff already hold `Sales.View`; this correction does not revoke that commercial read grant. |
| Finance invoices | `Finance.View` | Settlement and invoice amounts remain available. `CostAmount` requires `Reports.Sensitive`. |
| Dashboard profit/cost/margin | `Reports.View` | Existing `Reports.Sensitive` and `Sales.View` check remains in force. |

The API projects response records after authorization; it does not zero or modify historical entities. Product and order creation retain HTTP 201 and their Location header. Projected responses use `Cache-Control: no-store`. Generic errors retain their existing Problem Details response.

Purchase total sorting follows the same commercial permission as the returned total. The API returns 403 for `kind=1&sort=total` without that grant, and the corresponding table header does not offer sorting. This prevents disclosing the ranking of hidden purchase amounts.

Permissions are read from the current profile on every request. Existing bearer tokens therefore lose field visibility immediately after a role grant is removed. Sessions additionally check revocation, disabled/locked user state and security stamp at authentication.

`SecurityBoundaryTests` uses ordinary user provisioning/login APIs and the shared SQL Server collection. It covers the built-in role matrix, stock quantities without valuation, warehouse purchase contracts, sales contract visibility, invoice COGS, workbook price cells, catalog editing and grant removal on an existing token. Role changes restore the original grants in `finally`. Coordinating checks must run against a separate MiniErp test database; results are reported in the task verification, not assumed here.

## Approval overrides

`Orders.SelfApprove` overrides maker separation for the creator, latest editor, latest submitter and unknown legacy creator. `Orders.ApproveAboveLimit` is additionally required when the rounded order total is greater than or equal to configured `Orders__ApprovalThresholdVnd`. Neither override replaces the module Approve grant. An unset threshold disables only the amount check. Default Manager grants contain neither override; administrators retain their permission bypass. Actor IDs come from audit events, without inventing attribution for migrated records.

## Milestone 3: quyền tín dụng và đảo thu chi

| Tác vụ | Quyền bắt buộc |
| --- | --- |
| Sao kê `/finance/statement`, tín dụng khách hàng `/finance/credit-exposure/{partnerId}` | `Finance.View` |
| Tín dụng của đơn `/orders/{id}/credit-exposure` | `Sales.Approve` hoặc cả `Finance.View` và `Sales.View` |
| Duyệt đơn bán vượt hạn mức dương | `Sales.Approve` cùng các điều kiện duyệt hiện hành, thêm `Sales.OverrideCreditLimit` và lý do |
| Đảo phiếu `/finance/payments/{id}/reverse` | Đồng thời `Finance.View`, `Finance.Post`, `Finance.Reverse` |
| Đổi hạn mức của khách hàng đã tồn tại, kể cả giảm hoặc đặt 0 | Đồng thời `Catalog.Update` và `Finance.ChangeCreditLimit`; giữ nguyên hạn mức để sửa liên hệ chỉ cần `Catalog.Update` |

`Finance.Reverse` và `Sales.OverrideCreditLimit` được cấp độc lập theo vai trò; mặc định chỉ quản trị viên có hai quyền này. Kế toán có quyền thu chi không mặc nhiên được đảo, người duyệt đơn không mặc nhiên được vượt hạn mức. Hạn mức 0 là không giới hạn. Thay đổi quyền vẫn được kiểm tra ở máy chủ với phiên hiện tại; giao diện xác nhận không thay thế chính sách này.

`Finance.ChangeCreditLimit` cũng được cấp độc lập, mặc định chỉ quản trị viên có. `Catalog.Create` vẫn cho phép đặt hạn mức ban đầu khi tạo khách hàng, bao gồm 0; nhật ký ghi riêng chính sách ban đầu. Mọi thay đổi hạn mức sau đó cần quyền mới cùng `Catalog.Update`, so sánh giá trị đang lưu và rowversion trước khi sửa. Nhật ký `ChangeCreditLimit` lưu người thực hiện và hạn mức trước/sau theo định dạng số bất biến; sửa liên hệ với hạn mức không đổi không tạo sự kiện thay đổi hạn mức.
