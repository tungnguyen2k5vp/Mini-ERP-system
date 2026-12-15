# Project status

## Playwright/UI audit · 2 December 2026

Audit trên DB QA mới đạt 106/107 E2E lần đầu; ca login operator WebKit còn lại đạt 3/3 khi chạy riêng, nguyên nhân chưa chốt. MES 36/36 WCAG/overflow và 29 lượt Axe bổ sung đạt; build backend/frontend và lint đạt. Đã xác nhận mất ghi chú chưa lưu khi rời form đơn mua/phiếu kho, mất trạng thái đối chiếu CSV khi rời trang và nhãn sản phẩm MES không khôi phục từ URL. Chưa sửa mã ứng dụng trong lượt audit. Ưu tiên củng cố nhập liệu và mobile trước tính năng mới. [Báo cáo, cách tái hiện và lộ trình](QA_REVIEW_20261202.md).

## MES và chất lượng · 30 November 2026

MES đã hoàn tất phạm vi local trên nhánh `feature/mes-quality`: lệnh theo serial, ba công đoạn, trạm giả lập, CSV nguyên tử, lịch sử và FPY/pass theo lượt/WIP lịch sử. Preview ở migration 14; diễn tập restore 13→14 giữ nguyên fingerprints mọi bảng nghiệp vụ cũ. Đạt 27 unit + 143 integration/application (1 capacity opt-in skip), 9/9 kịch bản MES trên ba engine và 36/36 WCAG/overflow desktop/mobile. Cả 98 ca ERP cũ có lượt đạt qua các run/rerun đã lưu; runtime SQL và demo replay đạt. [Bằng chứng và giới hạn](MES_VERIFICATION.md) · [Tiến độ](MES_IMPLEMENTATION_PLAN.md) · [Hướng dẫn](MES_GUIDE.md).

## V3 · 29 November 2026

Milestones A–G are delivered locally through migration 13. F adds the read-only assistant with private history, permission-bound sources and strict provider limits; the real provider stays disabled/unconfigured. Its reviewed run passed 24 unit + 131 integration/application (one capacity opt-in skipped), nine browser cases and desktop/mobile review. G adds a tested order-ID security fix, history-preserving recovery/upgrade rehearsals, runtime-grant checks, zero-advisory dependency scans, local read measurements, separate production templates and portfolio updates including 50 detailed V3 interview questions. The final browser regression passed **98/98** (40 Chromium, 29 Firefox, 29 WebKit). Hardware scanner/camera/printer, real AI provider and actual production TLS/container behavior remain unverified. [G evidence and boundaries](V3_MILESTONE_G.md) · [F](V3_MILESTONE_F.md) · [E](V3_MILESTONE_E.md) · [D](V3_MILESTONE_D.md) · [C](V3_MILESTONE_C.md) · [A](V3_MILESTONE_A.md) · [B](V3_MILESTONE_B.md).

V2 milestones 1–3 cover reconciliation, sales costs by line, Vietnam business-day cutoffs, versioned document edits, approval permissions, late-order alerts, customer credit and payment correction. Milestone 4 covers quotations and pricing. [V2 scope and acceptance](UPGRADE_V2_PLAN.md)

Updated 2026-11-29. [Test evidence](TEST_REPORT.md) · [Handover](HANDOVER.md) · [Open checks](NEXT_STEPS.md)

| Earlier V1 milestone (evidence through 2026-11-27) | Implemented and checked |
| --- | --- |
| 1–3. Foundation, catalog and stock | Existing Identity, catalog, partner, inventory and reversal regression suites pass against SQL Server and Chrome. |
| 4. Purchasing | Approval, partial receipt, over-receipt rejection, return, reversal, supplier history and source-linked payables. |
| 5. Sales | Atomic reservations, competing approvals, partial shipment, release on cancellation, returns and recorded shipment cost. |
| 6. Internal finance | Invoice-per-movement, credit offsets, cash-backed refunds, multi-invoice allocation, concurrency, aging and reconciliation. |
| 7. Reports and UI | Role-specific dashboard, product ranking and gross margin, historical stock with low/slow filters, audit, search, workbook validation and printable documents. |
| 8. Operations | Locked installs, advisory checks, structured logs, a copy-only restore rehearsal, a 100,000-movement SQL benchmark and verified Compose startup on Windows and Ubuntu CI. |
| 9. Portfolio | English/Vietnamese README, workflow and ERD diagrams, screenshots, real PDF, CV notes, 100 backend interview questions, 25 React prompts and 50 SQL exercises. |

The original 6-month commercial demo contains 100 purchase orders, 200 sales orders, 370 internal invoices/credits and 200 partial payments. Each is generated through the normal application services. An isolated warehouse and deterministic command IDs keep it separate from existing stock.

[Local and container deployment](DEPLOYMENT.md) · [SQL performance](SQL_PERFORMANCE.md) · [Known issues](KNOWN_ISSUES.md)

## V2 milestone 3 status - 27 November 2026

Sales approval uses positive debt per order and the remaining unbilled commitment. Full cash reversals append linked records and take effect in statements at their posting time. The final local run passed 14 unit tests, 75 SQL Server integration tests, three Vitest cases and 44 Playwright cases. [Upgrade and browser evidence](TEST_REPORT.md)

The Minh An scenario uses its own `DEMO-TD` warehouse (Kho mô phỏng tín dụng). Reversing the 180,000 VND receipt and posting the correct 120,000 VND leaves 360,000 VND debt and 120,000 VND unbilled against a 500,000 VND limit. [Walkthrough](DEMO_GUIDE.md)
