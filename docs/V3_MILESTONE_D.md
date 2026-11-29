# V3 D · Barcode, lô và hạn dùng

Đã nghiệm thu local trên DB riêng ngày 28/11/2026. Không thay đổi giá vốn bình quân SKU/kho, không sửa ledger cũ, không kích hoạt quản lý lô trên hàng tồn lịch sử. Thiết bị quét/camera/máy in vật lý chưa được xác minh.

## Quyết định nghiệp vụ

- Barcode là chuỗi ASCII phân biệt hoa/thường, giữ số 0 đầu. Một mã gắn cố định SKU + đơn vị + hệ số đã chốt. Ngừng mã thay vì tái gán. Hệ số hiện hành khác bản in thì báo lỗi và yêu cầu mã mới; server kiểm tra lại khi lưu phiếu quét.
- Sản phẩm bật quản lý lô một chiều khi tồn/giữ hàng ở mọi kho bằng 0, không còn đơn mở hoặc phiếu kho nháp. Khóa cutover độc quyền trước khóa sản phẩm; giao dịch thường lấy khóa dùng chung trước các khóa nghiệp vụ. Không tự dựng lô mở đầu.
- Lot code chuẩn hóa theo sản phẩm; ngày sản xuất/hạn dùng thuộc danh tính lô và không sửa trên phiếu sau. Vị trí hiện tại là kho; chưa có phân hệ ô/kệ. Hạn dùng tính theo ngày Việt Nam, còn hợp lệ hết ngày in trên lô.
- FEFO chọn lô vật lý còn hạn, hạn gần trước, ID ổn định khi cùng hạn; lô không có hạn nằm cuối. Hạch toán vẫn dùng moving average SKU/kho. Không suy ra FIFO valuation từ FEFO.
- Phiếu nhập ghi lô cụ thể, tổng bằng số lượng cơ sở. Xuất/chuyển thông thường tự FEFO; chuyển giữ nguyên danh tính và ngày. Mọi số lượng phân bổ lô nhập API dùng đơn vị cơ sở, kể cả khi dòng đang nhập theo thùng/hộp.
- Trả hàng cần đúng lô thực tế thuộc nguồn đơn, không vượt lượng chưa trả. Trả nhà cung cấp được dùng lô hết hạn nhưng không làm mất phần hàng còn hạn đang giữ cho đơn khác. Nguồn trước cutover không có bằng chứng lô bị chặn, không tự gán lô giả.
- Kiểm kê nhập số đếm tuyệt đối từng lô, gồm mọi lô đang có số dư dương (ghi 0 nếu mất hết). Lô lịch sử đã bằng 0 là tùy chọn. Số lượng tổng vẫn khớp dòng cơ sở. Version tồn tổng phát hiện mọi thay đổi lô, kể cả đổi giữa hai lô với tổng bằng 0 hoặc thêm lô số dư 0.
- Giới hạn hiện tại: 100 phân bổ trên dòng nhập/điều chỉnh/trả; 1.000 phân bổ kiểm kê và 1.000 lô có tồn dương trên mỗi SKU/kho. Nhập, chuyển và đảo đều kiểm tra ngưỡng này; thêm vào lô hiện hữu vẫn hợp lệ ở ngưỡng. Cần phiên kiểm kê phân trang trước khi nâng ngưỡng, không bỏ qua hoặc cắt bớt dữ liệu.
- Đảo áp dụng ngược chính xác các lot movements gốc; không chạy lại FEFO. Tuân thủ quy tắc biến động mới nhất ở cả tồn tổng và lô. Nguồn không có thông tin lô trước cutover không được đảo thành tồn vô danh.
- Tồn tổng, số dư lô, movements, đơn, tài chính và audit nằm cùng transaction. Quyền đọc lô không trả giá vốn/giá mua; bật lô cần Catalog.Update và Inventory.Post.

## Schema và API đang nối

Migration 12 `20261128101816_WarehouseLotsAndBarcodes`: bảng barcode, tracking/lots/balances/allocations/movements bổ sung; restrictive FK, rowversion, unique/check constraints. Down chặn khi đã có cấu hình/dữ liệu mới cần giữ. Không backfill hay sửa dữ liệu cũ.

`GET/PUT /products/{id}/barcodes`; `POST /barcodes/scan`; `GET/PUT /inventory/lot-tracking/{id}`; `GET /inventory/lots`; `GET /inventory/lots/{id}/movements`. Stock/fulfillment line thêm `Lots` tùy chọn; stock line thêm `Barcode` để revalidate scan. Hợp đồng không có các trường này giữ semantics cũ.

## Kiểm tra

Backend build đạt 0 warnings/errors. `.work/v3/d-sql-final.log`: 24 unit và 110 integration/application đạt, 1 capacity opt-in bỏ qua. Mọi migration đã áp dụng trên DB thử riêng; preview migration 12 giữ nguyên các hash lịch sử đã đo (`d-history-before/after.txt`). EF báo không có model changes chưa migration.

Lượt SQL đầu có 3 lỗi: fixture count thiếu lý do bắt buộc, hai HTTP 500 của barcode do EF không dịch lọc sau constructor projection. Đã sửa fixture và thứ tự truy vấn, không nới quy tắc. Sau review, thêm bảo vệ giới hạn lô dương trên mọi đường và đối chiếu dấu aggregate/lot khi đảo độc lập với wall-clock. Sáu LotTests và hai BarcodeTests đạt trên DB riêng, sau đó toàn bộ suite đạt như trên. Reviewer nguồn xác nhận cả hai finding đã giải quyết; không tự chạy SQL trong lượt review.

Frontend typecheck/lint/build và **10 Vitest** đạt; chỉ có hai annotation notices upstream Zod đã có. `.work/v3/d-chromium.log` đạt **34/34** hồi quy toàn ứng dụng; `d-cross.log` đạt **4/4** ca barcode/lô trên Firefox/WebKit. `d-barcode-captures.log` đạt thêm **1/1** Chromium để chụp nhãn ở đầu trang. Checked Axe/overflow đạt, ảnh 1280/390 đã xem; reviewer độc lập xác nhận **ship** cho list/trace/receipt/registry và scanner. Reviewer dùng ảnh/source, không tự thao tác thiết bị.

Lượt browser đầu lỗi locator implicit label và đã dừng sau các lỗi đó. Đã dùng accessible combobox chính xác, giữ log thất bại. Lượt debug sau phát hiện tên sản phẩm quét còn trống dù ID đã chọn: autocomplete nay đồng bộ lựa chọn từ ngoài, giữ ký tự đầu khi gõ đổi sản phẩm; có unit regression và browser thật. Không vô hiệu hóa test hay đổi nghiệp vụ để qua test.

[Lô desktop](screenshots/v3-d-lots-1280.png) · [Lô mobile](screenshots/v3-d-lots-390.png) · [Truy vết desktop](screenshots/v3-d-lot-trace-1280.png) · [Truy vết mobile](screenshots/v3-d-lot-trace-390.png).
