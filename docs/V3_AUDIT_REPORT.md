# Audit V3 · 27/11/2026

Cập nhật 29/11: A–G đã bàn giao local; schema hiện tại có 13 migrations và hồi quy cuối đạt 98/98 browser. Đọc [kế hoạch V3](UPGRADE_V3_PLAN.md) và [test report](TEST_REPORT.md) để xem kết quả mới nhất và giới hạn kiểm chứng. Phần baseline bên dưới ghi trạng thái lúc audit ban đầu, không mô tả schema/code hiện tại. A-01–A-06 có bằng chứng trong [A](V3_MILESTONE_A.md); B-01 trong [B](V3_MILESTONE_B.md). [G](V3_MILESTONE_G.md) bổ sung bản sửa ẩn ID đơn ngoài quyền, diễn tập restore/nâng cấp giữ lịch sử, kiểm tra runtime grants, dependency advisories và tài liệu portfolio.

Baseline kiểm tra trực tiếp trên nhánh hiện tại, không giả định tài liệu V2 đã bao phủ V3. Các thay đổi hướng dẫn vai trò có trước được giữ nguyên; diff đầu phiên lưu ở `.work/v3/user-changes-before.patch`.

## Baseline đã chạy

- Build .NET thành công; 14 unit tests và 75 SQL Server integration tests đạt, không bỏ qua. Database riêng `MiniErp_Test_V3_20261127`; kết quả `.work/v3/baseline-sql/`. Lượt sandbox đầu bị chặn TLS; lượt chạy có quyền truy cập SQL giữ nguyên Encrypt=True đã đạt.
- Frontend lint, typecheck trong build, production build và 4 Vitest tests đạt. Cảnh báo annotation của Zod đến từ dependency, không phải lỗi biên dịch.
- Migrations hiện có: 7, đến `CreditAndPaymentCorrections`. Quotation, price list, inventory planning và AI chưa có trong code.
- Chưa chạy baseline E2E ở checkpoint này. Chưa đo 10.000/100.000 sản phẩm.

## Phát hiện

| Mã | Mức | Loại | Vị trí / bằng chứng | Ảnh hưởng và tái hiện | Giải pháp / nghiệm thu | Trạng thái |
| --- | --- | --- | --- | --- | --- | --- |
| A-01 | High | Đã xác minh | `OrderService.OptionsAsync`, `StockService.ProductOptionsAsync`: ToArrayAsync toàn bộ sản phẩm active; `orders.tsx` gọi cả khi chỉ lọc đối tác | Response và bộ nhớ tăng theo catalog; mở danh sách đơn hoặc phiếu mới đều tải catalog | Lookup phân trang, SKU chính xác ưu tiên, tên/danh mục, tối đa 50; UI debounce/cancel/keyboard; giữ API cũ trong giai đoạn tương thích | Đã nghiệm thu A; benchmark 100k |
| A-02 | High | Đã xác minh | `deploy/nginx.conf` chỉ gửi X-Real-IP; `Program.cs` rate limit theo RemoteIpAddress, chưa có forwarded headers | Các người dùng qua proxy chia sẻ bucket IP của Nginx | Chỉ tin proxy đã cấu hình, ghi đè header tại Nginx; test spoofing và bucket riêng | Đã nghiệm thu Nginx local |
| A-03 | High | Đã tái hiện và sửa | `frontend/src/lib/api.ts`: pendingRefresh chỉ trong một tab; `IdentityService.RefreshAsync` rotation với rowversion | Hai tab có thể gửi cùng cookie; một lượt bị 401 | Tái hiện có kiểm soát, dùng Web Locks cho cookie requests; giữ rotation/HttpOnly/server validation | Đã nghiệm thu ba browser engines |
| A-04 | Medium | Đã xác minh | `CatalogService.Snapshot` chỉ lưu mã/tên/trạng thái; audit API không trả trước/sau | Thay giá, minimum stock, đơn vị, điều khoản thanh toán không truy được nội dung thay đổi | Snapshot có cấu trúc, field diff, request/correlation, lọc actor/entity, timeline; kiểm tra quyền tài chính và lịch sử cũ | Đã nghiệm thu A |
| A-05 | Medium | Đã xác minh | `orders.tsx` chứa cả trang danh sách, form và điều phối chi tiết | Khó sửa và kiểm tra form riêng | Tách theo trách nhiệm thực tế; giữ query keys, version, identity và form khi refetch | Đã tách form/options, hồi quy đạt |
| A-06 | Medium | Đã kiểm thử | `App` bỏ cây route khi session trở thành null | Có thể mất form đang nhập sau khi phiên hết hạn | Kiểm thử refresh/network/session revocation; giữ form trong lúc xác thực lại cùng tài khoản | Đã nghiệm thu A và hồi quy router B |
| B-01 | High | Thiếu tính năng lúc baseline | Chưa có entity/endpoint báo giá và bảng giá; `OrderLineInput` chỉ có Quantity/UnitPrice | M4 chưa thể demo, chưa có discount snapshot và conversion | Triển khai milestone B sau khi A đạt; migration không đổi ledger cũ | Đã triển khai; evidence B, base UOM |

Review B tìm thấy và sửa bốn vấn đề thực tế: cạnh tranh đổi đơn vị/chuyển đơn và đổi đơn vị sau khi có chứng từ; đổi request ID sau phản hồi tạo bị mất; sửa ghi chú làm đổi nhãn sản phẩm snapshot; preview thiếu so sánh giá tham chiếu/nguồn. Reviewer kiến trúc chấm cả bốn resolved sau sửa; unit/SQL và browser có regression tương ứng. UI review yêu cầu hiển thị đầy đủ tiền theo từng dòng trên mobile; kết quả cuối nằm trong TEST_REPORT.

## Những nền tảng giữ lại

Các đường ghi tồn kho, reservation, fulfillment, hóa đơn và audit dùng giao dịch SQL; retry có request identity; sửa nháp dùng rowversion. Authorization kiểm tra grants hiện hành phía server; JWT có kiểm tra phiên, refresh token chỉ lưu hash trong SQL và HttpOnly cookie. Chưa phát hiện lỗi Critical đã tái hiện trong baseline. Các tình huống mới vẫn phải có kiểm thử riêng.

Docker/CI, dependency advisories, migration history fingerprints, benchmark, giao diện thật và cross-browser được kiểm tra tại cuối milestone; chưa coi tài liệu cũ là bằng chứng V3.
