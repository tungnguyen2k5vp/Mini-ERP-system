# Security

## Assistant and reporting

The assistant’s external provider is off by default. Saved conversations are account-scoped and use fixed mode/date titles. The server rechecks current permissions before delivering an answer, replaying a turn, returning history or accepting feedback. A withdrawn grant hides the whole turn payload, including the question, evidence, citations and vote. Curated document reads use fixed identifiers and recheck their own grants. [Endpoint and source permissions](API_PERMISSION_MATRIX.md)

When explicitly enabled, the provider receives the current question and permitted evidence. Prior conversations, credentials and source hyperlinks stay out of the request body. The model can only return an explanation and citation IDs from that request. The browser renders the reply as text and uses server-supplied links. Evidence comes from allowlisted read services. Assistant writes are confined to conversations, turn states and feedback.

The provider uses a server-configured HTTPS endpoint with redirects and cookies disabled. The configured timeout is 15–60 seconds, the input cap is at most 24 KiB, the output allowance is at most 1,024 tokens, and the response body cap is 64 KiB. The SQL quota reservation precedes dispatch and pins charges to the Vietnam admission day. Account and global call and budget limits, a per-account short window, one active turn per conversation, and per-address throttling bound requests. Conversation and turn creation are capped at 100 and 1,000 per account per business day respectively. Stop and deadline updates protect terminal states from late responses. Dispatches with uncertain usage retain their reservation. A usage anomaly blocks further dispatches that day. [Fake-transport verification and provider limits](V3_MILESTONE_F.md)

The BI page, drill-down and workbook use the same section and field grants. The API omits protected KPI/column values and filters finance source events before serialization. The XLSX export uses numeric and inline-text cells and caps reports at 5,000 filtered groups.

## V3

Quotation pricing is server-owned: nullable input prices resolve from applicable rules; new manual changes require Pricing.OverridePrice. High explicit discounts need Pricing.ApproveDiscount plus reason at approval, alongside maker/threshold controls. Pricing.Manage gates every price-list/group/membership write; separate view grants do not expose member IDs or purchase prices. A preview token is an optimistic precondition, never authority to override. Copy/create request identity is actor-bound, and conversion remains a draft with normal credit approval pending. Audit monetary/group values are masked by module grants. [B verified rules and limits](V3_MILESTONE_B.md).

Forwarding is off without configured trusted IPs/CIDRs. Nginx replaces client For/Proto headers; API consumes one symmetric hop before rate limiting. The Web Lock serializes cookie POSTs where supported while tokens remain in memory/HttpOnly cookie with SQL hash/rotation validation. Reauthentication hides private routes and preserves a same-account tab's in-memory form. Audit snapshots are allowlisted business fields; System.Audit does not grant catalog or monetary access. [Verified scope, deployment and remaining boundaries](V3_MILESTONE_A.md)

Hạn mức khách hàng đã tồn tại không thể bị tăng, giảm hoặc xóa về 0 chỉ bằng `Catalog.Update`: cần thêm `Finance.ChangeCreditLimit`, mặc định chỉ quản trị viên có và cấp được riêng. Kiểm tra so với giá trị đang lưu cùng rowversion xảy ra trước mọi thay đổi liên hệ. Tạo mới vẫn dùng `Catalog.Create` để đặt chính sách ban đầu; nhật ký ghi riêng giá trị ban đầu và mọi thay đổi sau đó, kèm tác giả và hạn mức trước/sau.

`Finance.Reverse` và `Sales.OverrideCreditLimit` là quyền độc lập, mặc định chỉ quản trị viên có và có thể cấp riêng theo vai trò. Đảo thanh toán vẫn cần `Finance.View` và `Finance.Post`; vượt hạn mức vẫn cần `Sales.Approve` và các điều kiện duyệt khác. Hai hành động phải ghi lý do, người thực hiện và nguồn liên kết; không sửa chứng từ tiền gốc. Tín dụng hiện tại khác sao kê theo ngày chốt. API không cho lùi thời điểm thu chi/đảo qua sự kiện công nợ liên quan hoặc đảo làm tiền hoàn mất bảo đảm.

Server-side field permissions cover purchase price, COGS and margin across JSON responses, order sorting and Excel cells. Inspection of a sales source-cost discrepancy requires the same sensitive-cost grant as the numeric values. A restricted row is excluded before computing the exception count and page. [Endpoint and field matrix](API_PERMISSION_MATRIX.md)

Commercial routes resolve the stored order kind before applying its action grant. Missing orders and inaccessible module IDs receive the same response. A caller with read access receives 403 for a disallowed action. Fulfillment and reversal also require `Inventory.Post`. Finance reads and postings use separate grants. Dashboard, search and work queues filter by current permissions.

Order approval checks the creator, latest editor and submitter against the current approver inside the order transaction. Self-approval and approval at or above the configured VND threshold each require a separate grant. Warehouse edits preserve hidden costs on the server and reject explicit valuation changes by restricted users. [Approval and field permissions](API_PERMISSION_MATRIX.md)

Catalog import accepts one values-only XLSX of up to 2 MiB, at most 100 ZIP entries and 16 MiB of expanded data, with at most 10,000 product rows. It rejects formulas, external relationships, macros, embedding entries and XML DTDs. Catalog validation runs before a transactional insert. Product exports keep unauthorized purchase-price cells blank.

Operational request logs use route templates, status, duration and correlation IDs. Unhandled errors log exception type, method, path and correlation ID. The assistant HTTP client factory disables its request loggers. API responses set `Cache-Control: no-store`. Access tokens, session cookies, request bodies and connection strings are outside these log fields.

Identity hashes passwords with its configured password hasher and temporarily locks an account after five failed attempts. Login is rate limited. The API uses a configured Base64 signing key of at least 32 bytes. Refresh credentials are random and stored as SHA-256 hashes. SQL rowversion makes a rotation single-use. Session validation rejects disabled, expired, rotated-out and revoked credentials as appropriate. The refresh cookie has HttpOnly and SameSite=Strict, and Secure in production. Origin and a custom header protect cookie operations.

Changing a user’s role assignment or access status updates their security stamp. User and role administration remain restricted to Administrator. Changing a role’s grants updates the current SQL permissions for its members. Administrative accounts cannot be locked or reassigned through the ordinary user editor.

Development uses a local generated key and password under the ignored .work directory. Production uses external secrets and a separate provisioning command. The UI holds access tokens in memory and clears cached server data when the user changes. The confirmation dialog is separate from server-side authorization.

Responses expose a correlation ID for investigation. Login and changes to account access write audit records with bounded change details. No password, JWT, refresh credential or connection string belongs in audit records.

On 28 November 2026, npm audit reported zero vulnerabilities. The NuGet advisory check found zero vulnerable direct or transitive dependencies across all six solution projects using nuget.org. [npm results](../.work/v3/g-npm-audit.json) · [NuGet results](../.work/v3/g-nuget-audit.json)

Local source and integration coverage includes refresh rotation, proxy trust, hidden commercial fields, workbook safety, permission withdrawal on an existing token and assistant owner isolation. Live provider behavior, public TLS and authorization for an external deployment remain outside the local checks. [Test report](TEST_REPORT.md) · [Known issues](KNOWN_ISSUES.md)
