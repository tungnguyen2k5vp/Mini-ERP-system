# MiniErp

Ứng dụng vận hành doanh nghiệp phân phối dùng ASP.NET Core 10, SQL Server 2022 và React/TypeScript. Từ đơn đã duyệt, mở phiếu nhập hoặc xuất, biến động kho, hóa đơn nội bộ và phân bổ thu chi. V3 đã bàn giao cục bộ các mốc A–G đến migration 13; hồi quy cuối đạt 98/98 trên ba trình duyệt. Provider AI thật và triển khai production chưa được kiểm chứng. [README tiếng Anh](README.md) · [Các mốc V3](docs/UPGRADE_V3_PLAN.md) · [Kết quả kiểm thử](docs/TEST_REPORT.md)

Phần MES bổ sung migration 14 cho sản xuất theo serial và báo cáo chất lượng. [Kiểm chứng MES](docs/MES_VERIFICATION.md) ghi riêng kết quả và phạm vi.

## Quy trình đã triển khai

| Nghiệp vụ | Thao tác để thử |
| --- | --- |
| Tài khoản và danh mục | Tìm SKU theo trang, sửa theo phiên bản, xem thay đổi trước/sau trong nhật ký đúng quyền. Nội dung đang nhập được giữ khi xác thực lại trong cùng thẻ. [A](docs/V3_MILESTONE_A.md) |
| Báo giá và bảng giá | Xem giá theo khách hàng, nhóm hoặc giá chung và theo số lượng. Duyệt chiết khấu, in báo giá, rồi tạo một đơn bán nháp từ báo giá đã được chấp nhận. [B](docs/V3_MILESTONE_B.md) |
| Hoạch định và quy cách | Xem tồn khả dụng, đơn mua về và nhu cầu chưa giữ theo SKU/kho. Tạo PO nháp từ đề xuất đã kiểm tra lại. Nhập theo thùng hoặc gói, theo dõi tồn theo đơn vị cơ sở. [C](docs/V3_MILESTONE_C.md) |
| Mã vạch, lô và hạn dùng | Gắn mã vạch với quy cách đã chốt, nhập mã hoặc quét kiểu bàn phím. Theo dõi luồng lô qua nhập, xuất, chuyển, trả và đảo. FEFO chọn lô vật lý, giá vốn tiếp tục dùng bình quân. [D](docs/V3_MILESTONE_D.md) |
| Phân tích quản trị | Xem đơn lập trong kỳ, doanh thu ghi nhận, thực thu, hiệu suất nhà cung cấp và vòng quay kho. Mở chứng từ đúng quyền và xuất Excel theo bộ lọc đang áp dụng. [E](docs/V3_MILESTONE_E.md) |
| Trợ lý ERP chỉ đọc | Tra tài liệu và xem lịch sử theo quyền. Bản xem trước đang tắt dịch vụ AI. Kiểm thử tích hợp dùng phản hồi HTTP mô phỏng để kiểm tra bảng số liệu, liên kết nguồn và hành vi của trợ lý khi gọi dịch vụ. [F](docs/V3_MILESTONE_F.md) |
| Sản xuất và chất lượng | Tạo và phát hành lệnh theo serial, ghi Lắp ráp → Kiểm tra → Đóng gói, nhập CSV nguyên tử, đối chiếu UUID khi gửi lại. Xem FPY, tỷ lệ PASS theo lượt và WIP lịch sử. [Hướng dẫn](docs/MES_GUIDE.md) · [Demo](docs/MES_DEMO.md) |

Khi duyệt đơn bán, MiniErp so sánh tổng nợ hóa đơn và cam kết chưa giao với hạn mức của khách hàng. Hạn mức 0 là không giới hạn. Người có quyền duyệt vượt mức phải ghi lý do. Kế toán được cấp quyền đảo phiếu có thể sửa sai khoản thu, chi hoặc hoàn tiền và tra tác động trên sao kê theo ngày. [Quy tắc tài chính](docs/FINANCE.md)

Mở **Công nợ & thanh toán → Lịch sử đối tác**, chọn **Công ty Phân phối Minh An**. Sau lần giao một phần từ **Kho mô phỏng tín dụng** (`DEMO-TD`) và điều chỉnh phiếu thu, khách còn nợ 360.000 đồng, có 120.000 đồng cam kết chưa giao và còn 20.000 đồng hạn mức. [Hướng dẫn demo](docs/DEMO_GUIDE.md)

| Phân tích bán hàng | Truy vết lô trên điện thoại |
| --- | --- |
| ![Phân tích bán hàng từ dữ liệu SQL đã kiểm thử](docs/screenshots/v3-e-bi-sales-1280.png) | ![Lịch sử lô và chứng từ kho](docs/screenshots/v3-d-lot-trace-390.png) |

[Báo giá PDF](docs/screenshots/v3-b-quotation.pdf) · [Hoạch định tồn kho](docs/screenshots/v3-c-planning-1280.png) · [Bản xem trước trợ lý](docs/screenshots/v3-f-assistant-disabled-390.png)

## Chạy cục bộ

Chạy trong thư mục dự án bằng PowerShell.

~~~powershell
.\scripts\setup.ps1
.\scripts\migrate-db.ps1
.\scripts\seed-demo.ps1
.\scripts\start-dev.ps1
~~~

Truy cập [MiniErp](http://localhost:5186). Email demo là admin@minierp.example. Mật khẩu được sinh riêng khi khởi tạo và lưu trong .work/dev.env.json. Dùng scripts/stop-dev.ps1 để dừng tiến trình của dự án.

Seed tạo 100 đơn mua và 200 đơn bán trong sáu tháng giao dịch mô phỏng. Các lần nhập, xuất, trả và thanh toán đều đi qua dịch vụ nghiệp vụ. Chạy lại seed giữ nguyên lịch sử đã ghi.

## Tài liệu dự án

- [Demo V3 trong 14 phút](docs/DEMO_GUIDE.md) · [Quy trình và quyền duyệt](docs/BUSINESS_WORKFLOWS.md)
- [Kiến trúc](docs/architecture/ARCHITECTURE.md) · [ERD](docs/diagrams/ERD.md) · [Sơ đồ trình tự](docs/diagrams/SEQUENCE_DIAGRAMS.md)
- [Quyền theo API](docs/API_PERMISSION_MATRIX.md) · [Bàn giao](docs/HANDOVER.md) · [Kiểm thử](docs/TEST_REPORT.md)
- [CV và câu hỏi phỏng vấn](docs/interview/README.md) · [Hiệu năng SQL](docs/SQL_PERFORMANCE.md) · [Giấy phép MIT](LICENSE)
