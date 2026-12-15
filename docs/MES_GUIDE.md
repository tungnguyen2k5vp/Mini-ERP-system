# Hướng dẫn sản xuất và chất lượng

Mở **Sản xuất → Lệnh sản xuất**, tìm lệnh theo mã hoặc sản phẩm, rồi chọn serial. Mỗi serial đi qua ba công đoạn cố định theo thứ tự **Lắp ráp → Kiểm tra → Đóng gói**.

[Chi tiết lệnh trên desktop](screenshots/mes-order-1280.png) · [Báo cáo trên điện thoại](screenshots/mes-quality-390.png)

| Vai trò | Công việc trong MES |
| --- | --- |
| Điều độ sản xuất | Tạo, phát hành và hủy lệnh đủ điều kiện. Theo dõi tiến độ và chất lượng. |
| Nhân viên sản xuất | Ghi kết quả lắp ráp và đóng gói. Tra cứu lệnh và lịch sử serial. |
| Nhân viên kiểm tra chất lượng | Ghi kết quả kiểm tra. Theo dõi chất lượng và lần thử của từng serial. |

Quản trị viên có cả năm quyền MES. Mỗi tài khoản thực hiện các thao tác theo quyền hiện tại; quản trị viên điều chỉnh tại **Vai trò và quyền**. [Ma trận quyền MES](API_PERMISSION_MATRIX.md#mes)

## Điều độ sản xuất

1. Chọn **Tạo lệnh sản xuất** và chọn một sản phẩm đang sử dụng từ danh sách tìm kiếm.
2. Dán từ 1 đến 1.000 mã serial, mỗi mã trên một dòng. Mã dài 1–64 ký tự, gồm chữ cái ASCII, chữ số hoặc `- _ . /`. Hệ thống bỏ khoảng trắng hai đầu, chuyển sang chữ hoa và giữ các số 0 ở đầu. Sửa các dòng trùng trước khi lưu.
3. Kiểm tra số lượng kế hoạch và danh sách đã chuẩn hóa rồi chọn **Lưu lệnh nháp**. Lệnh giữ danh sách serial, SKU, tên và đơn vị tính tại thời điểm lưu. Một mã serial chỉ thuộc một lệnh, kể cả khi lệnh đó đã hủy.
4. Đối chiếu lệnh nháp rồi bấm **Phát hành lệnh** để trạm bắt đầu ghi. Lệnh tự hoàn tất khi mọi serial đã đóng gói PASS.

Lệnh nháp hoặc đã phát hành còn đủ điều kiện hủy khi chưa có sự kiện công đoạn. Chọn **Hủy lệnh**, nhập lý do rồi chọn **Xác nhận hủy lệnh**. Nếu tạo lệnh bị mất phản hồi, dùng **Gửi lại yêu cầu tạo lệnh** để giữ nguyên danh sách và mã yêu cầu.

## Ghi kết quả tại trạm

Mở lệnh **Đã phát hành** rồi chọn mã trong bảng **Serial trong lệnh**. Đối chiếu serial, công đoạn, mã trạm và lần thử đang hiển thị. Chọn **PASS · Đạt** hoặc **FAIL · Không đạt**, thêm ghi chú nếu cần, rồi bấm **Ghi kết quả**.

| Trạm | Công đoạn | Quyền ghi |
| --- | --- | --- |
| `ASSEMBLY-01` | Lắp ráp | Nhân viên sản xuất |
| `INSPECTION-01` | Kiểm tra | Nhân viên kiểm tra chất lượng |
| `PACKAGING-01` | Đóng gói | Nhân viên sản xuất |

- PASS đưa serial sang công đoạn kế tiếp. Sau khi lắp ráp PASS, bàn giao serial cho kiểm tra. Sau khi kiểm tra PASS, bàn giao serial cho đóng gói.
- FAIL giữ serial lại tại công đoạn đó. Lần làm hoặc kiểm tra lại có số lần thử mới. Mỗi công đoạn nhận tối đa 100 lần thử trên một serial.
- Hệ thống từ chối bỏ bước, ghi lại bước đã PASS hoặc ghi tiếp sau khi serial hoàn tất. Mở **Lịch sử serial** để xem cả các lượt FAIL và PASS, người ghi, UUID, thời gian trạm báo và thời gian máy chủ ghi nhận.

### Khi mất phản hồi

Khi mất kết nối hoặc gặp HTTP 408, giao diện giữ nguyên UUID và nội dung sự kiện. Chọn **Đối chiếu UUID** để tìm kết quả đã ghi. Nếu máy chủ chưa xác nhận, dùng **Gửi lại cùng UUID**. Giữ trang đang mở cho đến khi nhận xác nhận.

Gửi lại từ cùng tài khoản, trên cùng lệnh, với cùng UUID và nội dung trả kết quả gốc. UUID cũ đi với nội dung đã đổi bị từ chối với HTTP 409. Quy tắc này áp dụng cả khi một sự kiện được gửi bằng API và gửi lại bằng CSV.

Nếu lần gửi lại được máy chủ từ chối rõ ràng vì serial đã được cấp cho lệnh khác hoặc công đoạn đã thay đổi, biểu mẫu mở lại để sửa hay chọn bước hiện tại. Khi phản hồi vẫn chưa rõ, giữ nguyên UUID và nội dung để đối chiếu tiếp.

## Nhập kết quả bằng CSV

1. Trên lệnh, mở **Nhập kết quả từ CSV** rồi bấm **Tải mẫu CSV**. Dùng tệp UTF-8 tối đa 1 MiB và 500 dòng dữ liệu. Giữ đúng sáu cột `eventId,serial,stationCode,outcome,occurredAtUtc,note`.
2. Điền UUID riêng cho mỗi sự kiện mới, serial của lệnh, trạm được cấp quyền và `PASS` hoặc `FAIL`. Lưu serial dưới dạng văn bản để giữ số 0 ở đầu. Sắp xếp các lượt theo trình tự công đoạn và lần thử. Đặt ghi chú chứa dấu phẩy hoặc xuống dòng trong dấu nháy kép và viết mỗi dấu nháy kép bên trong thành hai dấu nháy kép.
3. Để trống `occurredAtUtc` nếu dùng giờ máy chủ. Nếu điền, dùng ISO 8601 kèm múi giờ như `2026-11-30T09:30:00+07:00`. Giờ trạm phải từ lúc phát hành lệnh trở đi, từ thời điểm của sự kiện trước trên serial trở đi, và tối đa 5 phút sau giờ máy chủ.
4. Chọn tệp và bấm **Nhập tệp CSV**. Kết quả hiện số sự kiện mới và số dòng đã có. Một dòng lỗi hủy toàn bộ lần nhập. Đọc dòng và cột báo lỗi để sửa trước khi gửi lại.

Khi phản hồi nhập bị gián đoạn, giữ nguyên tệp và dùng **Gửi lại tệp CSV**. Một tệp có cả trạm kiểm tra và trạm lắp ráp hoặc đóng gói cần đồng thời quyền ghi kết quả của cả hai nhóm trạm.

## Đọc báo cáo chất lượng

Mở **Chất lượng sản xuất**, hoặc chọn **Chất lượng của lệnh** trên màn chi tiết. Lọc kỳ, lệnh và sản phẩm rồi bấm **Áp dụng lọc**. Kỳ gồm cả hai ngày đã chọn theo giờ Việt Nam, tối đa 367 ngày. Lượt thử vào kỳ theo thời gian máy chủ ghi nhận.

| Chỉ số | Cách đọc |
| --- | --- |
| Đạt lần đầu (FPY) | Số serial PASS ngay lần thử đầu tiên tại công đoạn, chia cho số serial có lần thử đầu tiên trong lịch sử được ghi trong kỳ. Một lần thử lại PASS vẫn giữ giá trị FAIL của lần đầu. |
| Đạt theo lượt | Số lượt PASS chia cho tổng lượt PASS và FAIL trong kỳ. Mọi lần thử lại trong kỳ đều được tính. |
| Lượt thử lại | Số sự kiện trong kỳ có số lần thử từ 2 trở lên tại công đoạn. |
| WIP tại thời điểm chốt | Số serial thuộc lệnh đã phát hành còn hiệu lực ngay trước mốc chốt, chưa đóng gói PASS ở mốc đó. Hệ thống dùng lịch sử tích lũy trước mốc chốt. Serial chưa ghi sự kiện nằm ở Lắp ráp. |

Mẫu số bằng 0 hiển thị **Chưa có lượt**. Kỳ đã qua chốt ở đầu ngày sau ngày kết thúc. Kỳ kết thúc hôm nay chốt theo giờ máy chủ khi lấy báo cáo. Chỉ số **Trong đó chờ làm lại** là phần WIP có kết quả gần nhất FAIL tại công đoạn.

Bấm tỷ lệ trong bảng công đoạn hoặc bảng phân bố lần thử để xem sự kiện nguồn cùng kỳ, lệnh và sản phẩm. Bấm mã serial trong bảng nguồn để mở lịch sử đầy đủ.

Trong bộ mẫu, Kiểm tra có 8 lần đầu với 6 PASS nên FPY là **75%**. Một serial FAIL rồi PASS khi thử lại, nên có 7 PASS trên 9 lượt và tỷ lệ đạt theo lượt là **77,7778%**. Có 3 WIP gồm 1 serial ở Lắp ráp và 2 serial ở Kiểm tra. [Chạy bộ mẫu và đối chiếu số liệu](MES_DEMO.md)

MES theo dõi việc thực hiện công đoạn và chất lượng. Xuất nguyên liệu, nhập thành phẩm và ghi giá vốn tiếp tục thực hiện bằng chứng từ kho và quy trình tài chính tương ứng.
