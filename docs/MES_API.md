# API sản xuất và chất lượng

Tiền tố `/api/v1/mes`. Mọi endpoint yêu cầu đăng nhập và quyền `Mes.View`. JSON dùng tên trường camelCase và enum dạng số. `id` của lệnh là số nguyên, `serialId` và `eventId` là UUID. Mỗi POST nhận tối đa 1 MiB. [DTO](../backend/src/MiniErp.Application/Mes/MesContracts.cs) · [Endpoint](../backend/src/MiniErp.Api/Mes/MesEndpoints.cs)

## Endpoint

| Phương thức và đường dẫn | Đầu vào | Kết quả | Quyền thêm |
| --- | --- | --- | --- |
| GET `/options` | | `MesOptions` gồm giờ server và ba trạm | |
| GET `/products` | `search, includeInactive, page, pageSize` | `Page<MesProductChoice>` gồm SKU, tên, đơn vị và trạng thái | `Mes.Quality` khi lấy cả sản phẩm ngừng sử dụng |
| GET `/orders` | `search, status, page, pageSize` | `Page<MesOrderRow>` | |
| POST `/orders` | `MesOrderInput` | 201, `MesOrderDetail` và header `Location` | `Mes.Manage` |
| GET `/orders/{id}` | `search, stage, page, pageSize` lọc bảng serial | `MesOrderDetail` gồm `order, serials` | |
| POST `/orders/{id}/release` | `{"version":"<base64>"}` | `MesOrderDetail` | `Mes.Manage` |
| POST `/orders/{id}/cancel` | `{"version":"<base64>","reason":"…"}` | `MesOrderDetail` | `Mes.Manage` |
| GET `/serials/{serialId}` | `page, pageSize` | `MesSerialTrace` gồm `order, serial, events` | |
| GET `/events/{eventId}` | | `MesEventRow` | |
| POST `/orders/{id}/events` | `MesEventInput` | `MesEventResult` gồm `event, duplicate` | Theo trạm |
| POST `/orders/{id}/events/batch` | `{"events":[…]}`, 1–500 lượt | `MesBatchResult` gồm `created, duplicates, results` | Theo mọi trạm trong lô |
| POST `/orders/{id}/events/csv` | Body `text/csv` | `MesBatchResult` | Theo mọi trạm trong tệp |
| GET `/orders/{id}/events/sample.csv` | | Tệp UTF-8 với tiêu đề và một ví dụ khi còn serial chưa hoàn tất | |
| GET `/events` | `from, to, orderId, productId, stage, attempt, serial, page, pageSize` | `Page<MesEventRow>` | |
| GET `/quality` | `from, to, orderId, productId` | `MesQualityReport` | `Mes.Quality` |

`Page<T>` có `items, pageNumber, pageSize, total`. Trang đầu là 1, kích thước mặc định 25, tối đa 100. Tìm sản phẩm tối đa 50 kết quả mỗi trang. Trạng thái lệnh lần lượt là Draft (1), Released (2), Completed (3), Cancelled (4).

## Tạo lệnh và ghi kết quả

Gửi `requestId, productId, serials` và `note` tùy chọn khi tạo lệnh. Sản phẩm phải đang hoạt động. Danh sách gồm 1–1.000 serial duy nhất toàn hệ thống, mỗi mã dài 1–64 ký tự ASCII chữ, số hoặc `- _ . /`. Server bỏ khoảng trắng hai đầu, chuyển sang chữ hoa và giữ số 0 đầu. Lệnh lưu SKU, tên và tên đơn vị tại thời điểm tạo. Gửi lại cùng requestId từ cùng tài khoản, với cùng nội dung chuẩn hóa, trả lệnh đã tạo. Thứ tự danh sách serial khi tạo không ảnh hưởng kết quả đối chiếu.

Phát hành cần lệnh nháp. Hủy cần lý do và lệnh nháp hoặc đã phát hành chưa có sự kiện. Truyền `version` từ phản hồi lệnh. Gửi lại đúng lệnh chuyển trạng thái khi trạng thái đích còn hiện hành, với cùng tài khoản, version gốc và lý do, trả kết quả mà không ghi thêm audit. Trạng thái lệnh tự chuyển Completed sau khi toàn bộ serial đóng gói PASS.

Ví dụ ghi một lượt PASS ở trạm lắp ráp.

```json
{
  "eventId": "0d952569-ad03-49a0-aaea-6f53e82adc8a",
  "serial": "0001-A",
  "stationCode": "ASSEMBLY-01",
  "outcome": 1,
  "occurredAtUtc": "2026-11-30T10:15:00+07:00",
  "note": null
}
```

| Bước | Mã trạm | Quyền ghi |
| --- | --- | --- |
| 1 Lắp ráp | `ASSEMBLY-01` | `Mes.Record` |
| 2 Kiểm tra | `INSPECTION-01` | `Mes.Inspect` |
| 3 Đóng gói | `PACKAGING-01` | `Mes.Record` |

Server suy ra công đoạn từ mã trạm. PASS (1) tiến một bước, FAIL (2) giữ nguyên bước. Sau PASS đóng gói, bước hiện tại bằng 4. `sequence` tăng theo từng serial, `attempt` bắt đầu từ 1 tại mỗi công đoạn và tối đa 100. Ghi chú tối đa 300 ký tự.

`recordedAtUtc` là lúc server ghi nhận. `occurredAtUtc` là giờ tại trạm, nhận ISO 8601 có múi giờ và được lưu UTC. Nếu trống, server dùng giờ ghi nhận. Giờ hiệu lực phải từ thời điểm phát hành, lớn hơn hoặc bằng giờ trạm của lượt trước và không muộn hơn giờ server quá 5 phút. Nếu trạm vừa báo giờ trong tương lai, lượt kế tiếp để trống phải đợi đồng hồ server bắt kịp.

UUID sự kiện có phạm vi toàn hệ thống. Server tính SHA-256 từ lệnh, ID người ghi, serial, trạm, kết quả, thời gian trạm và ghi chú đã chuẩn hóa. Thời gian trống giữ dấu hiệu trống trong hash. API, batch JSON và CSV dùng chung quy tắc. Retry sau khi mất phản hồi giữ nguyên UUID và payload. Cùng hash trả sự kiện gốc với `duplicate=true`, kể cả sau khi hoàn tất lệnh. Đổi tài khoản, lệnh hoặc nội dung với UUID đã dùng trả 409.

## Nhập CSV và tính nguyên tử

Gửi nguyên body UTF-8, chấp nhận BOM, tối đa 500 bản ghi dữ liệu. Ví dụ sau có đủ sáu cột theo thứ tự yêu cầu.

```csv
eventId,serial,stationCode,outcome,occurredAtUtc,note
0d952569-ad03-49a0-aaea-6f53e82adc8a,0001-A,ASSEMBLY-01,PASS,2026-11-30T10:15:00+07:00,
```

Outcome CSV nhận `PASS` hoặc `FAIL`. Bao trường có dấu phẩy hoặc xuống dòng trong nháy kép, nhân đôi dấu nháy kép trong trường. Khi một bản ghi nhiều dòng, vị trí báo lỗi dùng dòng vật lý bắt đầu bản ghi. Lỗi mã trạm hoặc quyền ghi chỉ rõ cột `stationCode`. Sai xác thực dữ liệu trả 400, thiếu quyền 403, không tìm thấy tài nguyên 404, xung đột trạng thái/UUID/version 409, vượt 1 MiB 413 và sai media type CSV 415. Phản hồi lỗi nghiệp vụ dùng Problem Details với `detail` và `code`.

Mỗi lô chỉ thuộc một lệnh. Server lấy khóa ứng dụng cấp transaction cho từng UUID khác nhau theo thứ tự tăng dần, tiếp theo khóa lệnh, rồi áp dụng bản ghi theo thứ tự đầu vào. Dòng trùng vẫn có vị trí trong `results`. Event, trạng thái serial/lệnh và audit cùng commit hoặc cùng rollback. Khi tạo lệnh, server khóa requestId trước, khóa các serial đã sắp thứ tự, rồi đọc sản phẩm để lưu thông tin tại thời điểm lập. Ràng buộc duy nhất trong SQL bảo vệ số thứ tự và số lần thử. [MesService](../backend/src/MiniErp.Infrastructure/Mes/MesService.cs)

## Báo cáo và thời điểm chốt

`from` và `to` là ngày Việt Nam (UTC+7) dạng `YYYY-MM-DD`, tính cả hai đầu, tối đa 367 ngày và đến hôm nay. Mặc định lấy 30 ngày đến `to`, hoặc đến hôm nay khi bỏ cả hai. Báo cáo và nguồn sự kiện lọc `recordedAtUtc` từ đầu ngày `from` đến trước đầu ngày sau `to`. Với ngày hiện tại, mốc cuối là giờ server. `asOfUtc` là cận trên loại trừ. Báo cáo dùng transaction đọc Serializable. [MesReport](../backend/src/MiniErp.Infrastructure/Mes/MesReport.cs)

- `stages[].firstPassYield` là tỷ lệ phần trăm PASS ở attempt 1 trên số serial có attempt 1 ở công đoạn đó được ghi trong kỳ. PASS ở lần thử lại không đổi kết quả lần đầu.
- `stages[].passRate` là tỷ lệ phần trăm PASS trên mọi lượt trong kỳ. `retestCount` đếm lượt có attempt > 1. `attempts` phân phối theo công đoạn và số lần thử. Các tỷ lệ làm tròn tới bốn chữ số thập phân, mẫu số 0 trả null.
- `wip` lấy serial thuộc lệnh đã phát hành trước mốc chốt và còn hiệu lực ngay trước mốc đó. Sự kiện cuối theo sequence trong toàn bộ lịch sử đến trước mốc chốt xác định bước. Serial chưa có sự kiện chờ lắp ráp. FAIL vẫn nằm trong `waitingCount` và đồng thời thuộc `failedCount`. PASS đóng gói được tính vào `completedSerials`. `releasedSerials = completedSerials + wipSerials`.
- Dùng `/events` với cùng kỳ, lệnh và sản phẩm để xem nguồn, sau đó lọc công đoạn, attempt hoặc mã serial chính xác. Lọc attempt bằng 1 để đối chiếu mẫu số FPY.

## SQL và rollback migration

Migration 14 `20261130064526_MesProductionQuality` bổ sung `mes.ProductionOrders`, `mes.Serials` và `mes.Events`. Các FK lịch sử dùng Restrict. Principal runtime `minierp_app` có SELECT/INSERT/UPDATE trên hai bảng lệnh và serial, SELECT/INSERT trên bảng sự kiện. Down chỉ xóa ba bảng khi cả ba đều rỗng. Một dòng dữ liệu MES bất kỳ khiến migration dừng bằng lỗi SQL 51000. [Migration](../backend/src/MiniErp.Infrastructure/Persistence/Migrations/20261130064526_MesProductionQuality.cs) · [Runtime grants](../deploy/provision-runtime.sh) · [ERD](diagrams/ERD.md)
