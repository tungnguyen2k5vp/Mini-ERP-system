# Bàn giao MiniErp

## MES · 30/11/2026

MES hoàn tất local trên nhánh `feature/mes-quality`, migration 14 `MesProductionQuality`. Preview API 5168/web 5186 dùng `MiniErp_Test_V3_Browser_20261127`; lịch sử ERP cũ đã đối chiếu khớp qua upgrade. Đạt 27 unit + 143 integration (1 capacity skip), MES 9/9, WCAG/overflow 36/36; 98 ca ERP cũ có lượt đạt qua các run/rerun. Đọc [hướng dẫn](MES_GUIDE.md), [demo](MES_DEMO.md), [API](MES_API.md), [kiểm chứng và giới hạn](MES_VERIFICATION.md), [kế hoạch](MES_IMPLEMENTATION_PLAN.md). Demo `MO-000001`: 25 event, 7 hoàn tất, WIP 3, Inspection FPY 75%; seed replay không thêm event. MES không tự ghi kho/tài chính. Chưa commit/push/merge/deploy phần này.

## V3 bàn giao local · 29/11/2026

Đọc [A](V3_MILESTONE_A.md), [B](V3_MILESTONE_B.md), [C](V3_MILESTONE_C.md), [D](V3_MILESTONE_D.md), [E](V3_MILESTONE_E.md), [F](V3_MILESTONE_F.md) và [G](V3_MILESTONE_G.md) trước các ghi chép V2 lịch sử bên dưới. A–G đã bàn giao local; migration mới nhất là 13 (`ReadOnlyAssistant`). Hồi quy cuối đạt 98/98 trên ba engine. G có diễn tập khôi phục/nâng cấp giữ lịch sử, đo hiệu năng, kiểm tra quyền runtime/advisories, cấu hình production riêng và tài liệu portfolio với 50 câu hỏi V3 đầy đủ. Bản local dùng `MiniErp_Test_V3_Browser_20261127` (web 5186/API 5168). Trợ lý AI đang tắt/chưa cấu hình: tài liệu và lịch sử vẫn hoạt động; provider success chỉ kiểm thử bằng fake transport có ghi rõ.

Giữ thay đổi hướng dẫn vai trò ban đầu (`.work/v3/user-changes-before.patch`). Không reset DB, sửa ledger cũ hoặc cấu hình Codex/9router. Chỉ push GitHub khi người dùng yêu cầu; merge và deploy production cần phạm vi cho phép riêng. `.work/v3/` chứa evidence local và secret bị Git bỏ qua; không in/commit thông tin xác thực. Hai DB restore mới được giữ lại sau drill; tên và kết quả trong `g-recovery.json` / `g-upgrade.json`. Runtime-grant probe chỉ ghi trong transaction rồi rollback. [Trạng thái nghiệm thu](TEST_REPORT.md) · [Giới hạn môi trường](KNOWN_ISSUES.md) · [Bước vận hành tiếp theo](NEXT_STEPS.md).

## Mốc 3 · Hạn mức và sửa sai phiếu thu chi · 27/11/2026

Migration thứ bảy là `20261127041408_CreditAndPaymentCorrections`. Khi duyệt đơn bán, hệ thống khóa khách hàng, cộng nợ hóa đơn và cam kết chưa giao, rồi so với hạn mức. Hạn mức bằng 0 là không giới hạn. Duyệt vượt mức cần quyền riêng và lý do. Phiếu đảo có liên kết tới phiếu thu, chi hoặc hoàn tiền gốc. Sao kê áp dụng bút toán đảo từ lúc ghi sổ. [Chính sách tín dụng và thu chi](FINANCE.md) · [Ma trận quyền](API_PERMISSION_MATRIX.md)

Mở **Công nợ & thanh toán → Lịch sử đối tác**, chọn **Công ty Phân phối Minh An** (`DEMO-TD`). Đơn bán 600.000 đồng đã giao 480.000 đồng. Trong sao kê có phiếu thu nhầm 180.000 đồng, phiếu đảo và khoản thu đúng 120.000 đồng. Dư hóa đơn là 360.000 đồng, cam kết chưa giao 120.000 đồng, còn 20.000 đồng trên hạn mức 500.000 đồng. Chọn liên kết đơn trong sao kê để xem lần duyệt ngoại lệ và phiếu giao gốc. [Kịch bản demo](DEMO_GUIDE.md)

Đã chạy 14 unit test, 75 ca tích hợp SQL Server, 3 ca Vitest và 44 ca Playwright. Hai lần diễn tập nâng cấp giữ nguyên dấu vân tay lịch sử. Bản cài mới và bản nâng cấp đều có số dư và giá vốn theo thứ tự giao dịch khớp sau hai lần chạy seed. [Báo cáo kiểm thử và ảnh](TEST_REPORT.md)

## Chạy bản thử trên máy này

~~~powershell
$env:MINIERP_TEST_CONNECTION = 'Server=lpc:localhost;Database=MiniErp_Test_V3_Browser_20261127;Integrated Security=True;Encrypt=True;TrustServerCertificate=True'
./scripts/start-dev.ps1 -TestDatabase
~~~

Khi bản thử đang chạy, dùng `./scripts/stop-dev.ps1` trước khi khởi động lại. Tài khoản Manager thử riêng được lưu trong `.work/v2-review-account.json` trên máy này. Các file trong `.work` được Git bỏ qua.

Mở http://localhost:5186, đăng nhập bằng `admin@minierp.example`. Trong PowerShell tại thư mục MiniErp, lấy mật khẩu bằng `(Get-Content .work/dev.env.json -Raw | ConvertFrom-Json).AdminPassword`. Administrator thử được cả duyệt vượt mức và đảo phiếu. Manager có thể duyệt đơn do người khác lập trong hạn mức và đọc sao kê.

## Chạy và kiểm tra

Chạy lần lượt `./scripts/setup.ps1`, `./scripts/migrate-db.ps1`, `./scripts/seed-demo.ps1`, `./scripts/start-dev.ps1`. API tại http://127.0.0.1:5168, kiểm tra `/health/ready`. Nếu cần khởi động lại dùng `./scripts/stop-dev.ps1`. Chạy `./scripts/test-all.ps1 -Browser` khi dịch vụ đã sẵn sàng. Integration tests dùng MiniErp_Test. Playwright thêm chứng từ mẫu vào database của bản xem trước. [Triển khai và CI](DEPLOYMENT.md)

## Những luồng đã nối

- Mở **Hướng dẫn vai trò** từ thanh điều hướng hoặc **Hồ sơ cá nhân**. Bảy vai trò có các bước thao tác, nơi bàn giao và cách xử lý tình huống. Lối tắt dựa trên quyền của tài khoản đang đăng nhập. Kiểm tra cả bảy tài khoản trên Chrome, vai trò kho trên Firefox và kế toán trên WebKit. Ảnh máy tính và điện thoại lưu tại `.work/role-guide-qa`.
- Mua hàng, duyệt, nhận một phần, trả hàng và ghi nợ nhà cung cấp. Bán hàng, giữ hàng khi duyệt, giao một phần, huỷ phần còn lại, phải thu và hoàn tiền theo số tiền đã thực thu.
- Từ đơn có thể theo đến phiếu kho và đối soát hóa đơn. Mỗi lần ghi sổ cập nhật kho, đơn, chi phí và hóa đơn trong một giao dịch SQL. Sửa sai qua chứng từ đảo hoặc chứng từ trả hàng.
- Dashboard theo quyền, báo cáo tồn theo kỳ, tuổi nợ theo thời điểm, đối soát, tìm kiếm, nhật ký, nhập/xuất Excel và bản in A4. Tài chính phục vụ vận hành nội bộ.
- Seed có kho mô phỏng riêng, 300 đơn trong sáu tháng và cả công nợ quá hạn. Bảy vai trò có sẵn gồm Administrator, Manager, Sales Staff, Purchasing Staff, Warehouse Staff, Accountant và Viewer. Tạo tài khoản nhân viên tại **Quản trị hệ thống → Người dùng**.

## Tiếp tục phiên mới

Đọc AGENTS.md, sau đó đọc [trạng thái](PROJECT_STATUS.md), [các quyết định](DECISIONS.md), [kết quả kiểm thử](TEST_REPORT.md) và [việc còn lại](NEXT_STEPS.md). Báo giá, bảng giá và chiết khấu đã hoàn thành trong V3 B; không triển khai lại. Quy tắc phân bổ số lẻ, unit/price snapshots, FEFO và assistant quotas được ghi trong từng milestone. Tài liệu V2 bên trên là bằng chứng lịch sử, không thay thế trạng thái V3 hiện tại.

[Demo từng bước](DEMO_GUIDE.md) · [Báo cáo SQL](SQL_PERFORMANCE.md) · [Bài tập và phỏng vấn](interview/README.md)
