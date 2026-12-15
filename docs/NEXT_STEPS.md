# Next steps

## Sau audit · 2 December 2026

Ưu tiên sửa guard rời form đơn mua/phiếu kho (P1), bảo vệ CSV chưa xác nhận và khôi phục tên sản phẩm khi mở URL báo cáo MES; điều tra ca login WebKit chưa ổn định. Tiếp theo cải thiện bảng/thứ bậc thông tin trên mobile. Nếu mở rộng MES, cân nhắc hàng đợi serial theo trạm, giữ màn hình theo lệnh hiện có. Đây là đề xuất, chưa triển khai trong lượt audit. [Tái hiện, tiêu chí nghiệm thu và bằng chứng](QA_REVIEW_20261202.md).

## MES · 30 November 2026

MES đã hoàn tất local trên `feature/mes-quality`; không còn chức năng MES nào đang chờ trong [kế hoạch](MES_IMPLEMENTATION_PLAN.md). Preview `MiniErp_Test_V3_Browser_20261127` ở migration 14, API 5168/web 5186. Đạt MES 9/9 trên ba engine, 36/36 WCAG/overflow, backend, runtime grants, seed replay và cả 98 ca ERP cũ qua các run/rerun. [Bằng chứng và giới hạn](MES_VERIFICATION.md). Chưa commit/push/merge MES; chỉ làm khi có yêu cầu GitHub tiếp theo. Giữ dữ liệu, tài khoản và cấu hình cá nhân. Trạm vật lý, tải lớn và production là phạm vi riêng; không reset hoặc deploy.

## V3 local delivery · 29 November 2026

A–G are complete within the local delivery scope. Final browser regression passed 98/98 after separating it from heavy SQL recovery work. Read [G evidence](V3_MILESTONE_G.md), [test results](TEST_REPORT.md), [D rules](V3_MILESTONE_D.md) and [F boundaries](V3_MILESTONE_F.md) before making further changes. Preview: `MiniErp_Test_V3_Browser_20261127`, API 5168/web 5186, migration 13. Keep nullable historical snapshots null and preserve all posted facts.

No additional application module is waiting for implementation in the agreed A–G scope. Follow-up environment checks are distinct from shipped local features: real AI provider integration/billing, physical scanner/camera/printer, manual assistive-technology review, and actual production TLS/certificates/runtime/network behavior. Docker engine was unavailable for the production-template startup check. Do not activate a provider, start public deployment, purchase services or change personal tooling as part of these checks without the corresponding authorization.

Retain B/C safeguards: exact net allocation, frozen factors, input-only retry identities, transaction locks, separate planning coverage, coherent source reads and protected audit fields. Any new migration must be rehearsed on an isolated DB and compared against history.

- Use the supplier-to-payment and customer-to-payment walkthroughs in [the demo](DEMO_GUIDE.md). Record follow-up product decisions against observable business rules and the regression suite.
- Inspect the latest [verification](TEST_REPORT.md), [deployment evidence](DEPLOYMENT.md) and [SQL measurements](SQL_PERFORMANCE.md) before repeating environment-dependent checks.
- Order status tracks fulfillment and finance tracks settlement separately. Legacy orders retain unit-price-only behavior; quotations and converted SO lines carry explicit discount/net snapshots.
- The portfolio includes quotations/pricing, unit conversions, keyboard barcode entry, optional lots/expiry, planning and BI. Statutory accounting and electronic tax invoices remain outside this product. The AI provider is deliberately disabled; guides and private history remain available.
- For a public deployment, separately authorize the target and verify TLS, environment-specific credentials and recoverability there. The local restore drill and development Compose configuration cover only their named targets.
