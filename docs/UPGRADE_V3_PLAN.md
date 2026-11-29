# Kế hoạch V3

Giữ modular monolith .NET 10 / SQL Server / React. Mỗi mốc phải có code, kiểm thử thật, migration tương thích nếu có và bàn giao trước khi sang mốc tiếp.

| Mốc | Phạm vi | Cổng nghiệm thu | Trạng thái |
| --- | --- | --- | --- |
| A | Audit, bounded product lookup, trusted proxy, refresh nhiều tab, structured audit, tách form | .NET/SQL, lint/typecheck/build/Vitest, E2E đường bị ảnh hưởng, kiểm tra lịch sử migration, desktop/mobile | Đã nghiệm thu local · [evidence](V3_MILESTONE_A.md) |
| B | Báo giá, duyệt, bảng giá, chiết khấu, chuyển thành đơn bán | Một báo giá/một SO khi retry và concurrency, snapshot tiền/quy đổi, partial/return/reversal chính xác; quyền và print | Đã nghiệm thu local · base UOM · [evidence](V3_MILESTONE_B.md) |
| C | Chính sách SKU/kho, incoming/demand, đề xuất PO nháp, multi-UOM | Không đếm đôi reserved, giải thích nguồn/công thức, kiểm tra lại khi tạo PO; không tự duyệt | Đã nghiệm thu local · [evidence](V3_MILESTONE_C.md) |
| D | Barcode; lot/expiry tùy chọn | Unique barcode; snapshot UOM; FEFO vật lý, giữ giá vốn bình quân SKU/kho; kích hoạt khi tồn và cam kết bằng 0 | Đã nghiệm thu local · [evidence](V3_MILESTONE_D.md) |
| E | BI theo vai trò, drill-down, filters, responsive | Khớp dữ liệu nguồn và permissions, exports cùng bộ lọc | Đã nghiệm thu local · [evidence](V3_MILESTONE_E.md) |
| F | Knowledge/business/inventory assistant | Chỉ API đọc có hợp đồng, citation/quyền/timeout/quota; trạng thái chưa cấu hình rõ ràng | Đã nghiệm thu local · provider tắt · [evidence](V3_MILESTONE_F.md) |
| G | Production readiness, performance, portfolio | Không deploy production; restore/migration diễn tập DB riêng, ảnh thật, demo và tài liệu hai ngôn ngữ | Đã bàn giao local · 98/98 browser · [evidence và giới hạn](V3_MILESTONE_G.md) |

Đọc [audit](V3_AUDIT_REPORT.md), [trạng thái](PROJECT_STATUS.md), [việc tiếp theo](NEXT_STEPS.md) và [bàn giao](HANDOVER.md) khi tiếp tục. Không thay đổi Codex/9router hay môi trường cá nhân. Không reset DB, sửa posted ledger, gửi thông tin ra khách hàng hoặc gọi AI trả phí. Push GitHub chỉ thực hiện khi người dùng yêu cầu; merge/deploy production cần cho phép riêng.
