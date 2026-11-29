# V3 E · BI và trải nghiệm theo vai trò

Đã nghiệm thu local ngày 28/11/2026 sau A–D. Không thay đổi schema hay dữ liệu lịch sử.

## Phạm vi

Giữ các báo cáo tồn, tuổi nợ, đối soát và dashboard hiện có. Bổ sung phân tích bán hàng theo kỳ/ngày-tháng-quý-năm, khách hàng, sản phẩm, danh mục hiện tại và người phụ trách báo giá khi có liên kết; hiệu suất nhà cung cấp; tồn và vòng quay theo SKU/kho. Không dựng dữ liệu nhân viên hoặc phân loại lịch sử chưa được lưu.

Các bảng dùng `BiColumn`, `BiRow`, `BiMetric`, `BiReport`, nguồn dùng `BiSource/BiSources`. Định nghĩa KPI, phạm vi kỳ, thời điểm cập nhật và các giới hạn đi cùng response. Chỉ có ba section allowlist sales/purchasing/warehouse. Module grants được kiểm tra lại ở server; các trường tiền/cost và liên kết tài chính theo đúng quyền nguồn. Không xuất các cột ẩn trái quyền.

Giá trị đơn là cohort đơn được lập trong kỳ; doanh thu/mua hàng ghi nhận là tổng invoice/credit có dấu tại thời điểm phát sinh; dòng tiền là payment events tại thời điểm ghi sổ. Không gán tiền thu theo SKU/danh mục khi nguồn chưa lưu phân bổ đó. Trả hàng không mở lại nhu cầu giao nhận gốc.

Vòng quay dùng giá vốn bán thuần trong kỳ chia giá trị tồn bình quân đầu/cuối kỳ theo phương pháp bình quân hiện có. Không có mẫu số dương thì trả null, không giả 0. Tồn lịch sử lấy ledger theo cutoff; reserved/available live được ghi rõ là hiện tại. Lô/hạn dùng tại ngày chốt dùng signed lot movements, không lấy số dư hôm nay để gọi là lịch sử.

`GET /reports/bi/{section}`, `/sources`, `/workbook` cùng bộ lọc và dữ liệu nguồn. API thường phân trang tối đa 100; xuất tối đa 5.000 dòng nhóm qua một snapshot đọc, quá giới hạn báo thu hẹp bộ lọc, không cắt ngầm trang đầu. XLSX lưu nhãn thành inline text để không biến mã/tên do người dùng nhập thành công thức Excel.

## Trạng thái kiểm tra

Backend build/SQL đã chạy. Lượt đầu `.work/v3/e-sql.log` đạt 24 unit + 117 integration/application, 1 capacity opt-in bỏ qua. Review độc lập sau đó phát hiện và đã sửa bốn vấn đề: workspace với bộ quyền tùy chỉnh làm lộ báo cáo nhạy cảm; giá vốn tổng thay đổi theo cách nhóm khi thiếu phân bổ lịch sử; kỳ chỉ có báo giá/thu tiền không mở được nguồn; và số dư phải trả thiếu nguồn hóa đơn kỳ trước. Mỗi lỗi có ca hồi quy; reviewer nguồn xác nhận cả bốn đã giải quyết.

`.work/v3/e-sql-reviewed.log` đạt **24 unit + 120 integration/application**, 1 capacity opt-in bỏ qua. Frontend typecheck/lint/10 Vitest/build đạt. Mốc E không thay schema, vẫn migration 12. Lượt browser bằng script đầu bị PowerShell dừng vì cảnh báo màu Node dưới ErrorActionPreference=Stop, chưa chạy chín ca; đã sửa bộ chạy, giữ log thất bại và chạy nghiệm thu lại.

Lượt browser sau phát hiện locator label implicit và lỗi focus thực tế khi đóng nguồn: đã chuyển test sang accessible combobox chính xác, dùng stable row ID để khôi phục focus sau React commit, giữ nguyên assert bàn phím. Tăng độ rộng cột định danh để mã/tên không xuống dòng từng từ. `.work/v3/e-browser-final.log` đạt **9/9** trên Chromium/Firefox/WebKit, kiểm tra số liệu thật, sources, Excel đúng bộ lọc áp dụng, saved filter, quyền nhân viên bán hàng và workspace kho. Checked Axe/overflow đạt ở 1280/390; root đã xem ảnh các view, reviewer độc lập chốt **ship** qua mười capture và source. Reviewer không tự chạy browser.

[Bán hàng](screenshots/v3-e-bi-sales-1280.png) · [Nguồn mobile](screenshots/v3-e-bi-drill-390.png) · [Kho](screenshots/v3-e-bi-warehouse-1280.png) · [Nhà cung cấp mobile](screenshots/v3-e-bi-purchasing-390.png) · [Workspace kho](screenshots/v3-e-bi-workspace-1280.png).

Workspace riêng cho Inventory.View + Inventory.Post chỉ truy vấn và trả phần vận hành kho, ngay cả khi có thêm Finance/Sales/Reports.Sensitive mà không có Reports.View. Không thay quyền mặc định. API dashboard/BI/báo cáo tài chính hiện có vẫn giữ chính sách. Tổng quan thêm lối tắt theo công việc, chỉ số tài khoản/vai trò/sự kiện theo quyền và lô hết hạn hiện tại. Những chỉ số hiện tại không được gọi là số dư lịch sử.
