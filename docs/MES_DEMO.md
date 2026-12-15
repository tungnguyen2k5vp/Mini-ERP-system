# Demo MES và chất lượng

Đưa API local đã áp dụng migration MES lên cổng 5168 với `scripts/start-dev.ps1` hoặc `scripts/start-dev.ps1 -TestDatabase`. Nếu cơ sở dữ liệu local còn trống, chạy `scripts/seed-demo.ps1` hoặc `scripts/seed-demo.ps1 -Test` cho cơ sở dữ liệu tương ứng trước khi mở demo. Script dùng quản trị viên trong cấu hình local và ghi dữ liệu qua API loopback.

```powershell
.\scripts\seed-mes-demo.ps1
```

Seed dùng sản phẩm danh mục `VP-06-01`. Nếu chọn mã khác, dùng cùng một sản phẩm cho các lần chạy lại, ví dụ `.\scripts\seed-mes-demo.ps1 -Sku VP-06-02`. Có thể chỉ định cổng API loopback bằng `-Port`. Cơ sở dữ liệu là cơ sở dữ liệu của API đang chạy.

Kết quả in ra có mã lệnh và kỳ theo giờ Việt Nam. Mở **Lệnh sản xuất** để tra lệnh, rồi mở **Chất lượng sản xuất**, chọn đúng lệnh và kỳ từ kết quả seed. Báo cáo và nguồn sự kiện được đối chiếu tự động với [kết quả kỳ vọng](../database/demo/mes-expected.json).

| Serial | Lịch sử tại Kiểm tra | Vị trí sau seed |
| --- | --- | --- |
| `MES-DEMO-0001` đến `0006` | PASS lần 1 | Hoàn tất |
| `MES-DEMO-0007` | FAIL lần 1, PASS lần 2 | Hoàn tất |
| `MES-DEMO-0008` | FAIL lần 1 | Chờ tại Kiểm tra |
| `MES-DEMO-0009` | Chưa kiểm tra | Chờ tại Kiểm tra |
| `MES-DEMO-0010` | Chưa kiểm tra | Chờ tại Lắp ráp |

Bộ mẫu có 25 sự kiện, 7 serial hoàn tất và 3 WIP. FPY Kiểm tra là 6/8 = 75%. Tỷ lệ PASS theo lượt là 7/9 ≈ 77,7778%, với 1 lượt kiểm tra lại.

Script phát hành lệnh nháp rồi gửi [CSV UTF-8](../database/demo/mes-events.csv) trong một lần nhập. Cột thời gian trạm trống để máy chủ dùng thời điểm tiếp nhận. UUID lệnh, UUID sự kiện và nội dung của từng dòng giữ nguyên qua các lần chạy. Lần đầu dự kiến ghi 25 sự kiện. Chạy lại với cùng tài khoản và sản phẩm dự kiến trả 25 dòng trùng với thời gian gốc. Có thể nhập lại chính tệp CSV trên cùng lệnh bằng quản trị viên đã chạy seed để quan sát kết quả trùng trong giao diện.

Các serial demo được giữ theo lịch sử MES. Nếu lệnh demo đã bị hủy hoặc số liệu trong kỳ đã thay đổi sau khi thao tác thủ công, script báo lỗi đối chiếu và giữ nguyên lịch sử. Dùng cơ sở dữ liệu local riêng để chạy lại kịch bản từ đầu.
