# Kiểm chứng MES · 30/11/2026

Nhánh `feature/mes-quality`, từ `main@c20856c`. Preview local dùng API 5168/web 5186, DB `MiniErp_Test_V3_Browser_20261127` ở migration 14 `20261130064526_MesProductionQuality`. Chưa commit/push/merge/deploy MES. Evidence local ở `.work/mes/`; không đưa cấu hình máy hay credentials vào Git.

| Kiểm tra | Kết quả |
| --- | --- |
| Backend | Debug/Release build 0 warning/error. Toàn solution: 27 unit pass, 143 integration/application pass, 1 capacity opt-in skip, 0 fail. `full-sql.log` và TRX ở `full-sql/`. |
| MES tập trung | Lượt cuối lọc đúng lớp đạt 3 unit + 10 integration, 0 fail/skip (`final-mes-sql.log`). Route/retest, actor-bound replay API/CSV, rollback, quyền mọi trạm, tranh chấp UUID/serial/cancel, snapshot/audit và kỳ qua nửa đêm Việt Nam. Bộ lọc rộng ban đầu còn chọn một ca finance có chữ timestamp; không tính ca đó là MES. |
| Schema/model | EF không có model changes chờ migration (`model-check-localenv.log`). Migration 14 chỉ thêm bảng/index/constraints MES; Down từ chối khi có bất cứ dữ liệu MES nào. |
| Lịch sử | COPY_ONLY/CHECKSUM/VERIFYONLY và restore mới `MiniErp_Test_Restore_6492B54068A849BFA60790258F971E79`. Nâng 13→14 trên restore và preview giữ nguyên fingerprints mọi bảng catalog/inventory/orders/finance/audit/assistant. Migration history thêm đúng bản ghi mới; CHECKDB đạt sau nâng cấp. `upgrade.json`, `history-*.txt`, `upgrade-checkdb.txt`. |
| Demo thật | Seed lần đầu created 25/duplicates 0, lần hai created 0/duplicates 25. Lệnh `MO-000001`: 7 hoàn tất, WIP 3, Inspection FPY 75%, pass theo lượt 77,7778%. Đối chiếu expected JSON qua API; `demo-first.json`, `demo-replay.json`. |
| Frontend | Lint, typecheck, 10 Vitest và production build đạt sau sửa phục hồi cuối (`retry-fix-*.log`); lint/typecheck sau sửa đồng bộ test báo giá cũng đạt. Vite còn hai thông báo upstream Zod đã có. |
| Giới hạn request | Kestrel thật trả 413 cho tạo lệnh JSON, ghi event JSON và CSV vượt 1 MiB (`http-body-limits.log`). Regression SQL kiểm JSON/CSV vượt hạn mức. |
| Runtime SQL | Trích chính 13 GRANT từ provisioner, user WITHOUT LOGIN trên DB MES test ghi/đọc MES và dùng applock/temp table/index thành công. Chín lệnh UPDATE/DELETE event, DELETE order/serial, DDL và UPDATE/DELETE finance/audit bị từ chối. Dữ liệu/principal probe rollback sạch. Harness ban đầu gặp 3930 vì REVERT trước rollback trong transaction doomed; sửa thứ tự và chạy exit 0, không mở rộng grants (`runtime-result.json`). |
| MES browser | 9/9 đạt trên Chromium/Firefox/WebKit (`browser-final.log`): tạo/phát hành, focus mobile, timeout sau commit, replay UUID, CSV atomic, quyền, số liệu và nguồn. Retry cạnh tranh giữ requestId/UUID cũ; server từ chối rõ ràng thì mở khóa sửa/điều hướng, không thêm event (sequence=1, UUID cũ 404). |
| UI review | 10 ảnh thật list/create/order/quality/trace ở 1280/390 px. Review độc lập sửa số lượng manifest trùng, lần thử serial hoàn tất và placeholder mobile. Có assert E2E panel trạm vào viewport sau chọn serial trên mobile. |
| Accessibility | Lượt cuối đạt 36/36, 0 fail/skip: sáu màn × hai viewport × ba engine, đủ wcag2a/wcag2aa/wcag21a/wcag21aa (`accessibility-final.log`). Counter/assert giữ đúng số tổ hợp; không bỏ rule. |
| ERP cũ | 98 ca khác nhau đều đã có lượt đạt theo các lượt bên dưới. Không tuyên bố một lượt 98/98 liên tục mới khi thực tế có rerun. |

ERP cũ gồm 40 ca Chromium, 29 Firefox, 29 WebKit. Lượt đầu (`browser-regression.log`) đạt 59, dừng ở Firefox planning do API SQL timeout -2. DMV sau lỗi không còn request/grant chờ nên chưa xác định nguyên nhân chính xác. Giữ nguyên SQL và timeout. Lượt tiếp (`browser-regression-remaining.log`) đạt cả 10 ca Firefox còn lại, gồm planning không đổi; WebKit đạt 21 rồi dừng ở test duyệt báo giá với HTTP 403.

Test báo giá nhập lý do ngay sau HTTP submit, trước khi callback UI xóa lý do bước trước; đã thêm chờ nút hành động cũ biến mất trước bước tiếp, không sửa quyền/lý do. Tám ca WebKit còn lại đạt (`browser-regression-webkit-tail.log`). Tổng ca khác nhau đạt: 40 + 29 + 29 = 98. Mọi ảnh baseline bị ghi lại đều được lưu evidence và phục hồi nguyên bytes từ bản sao trước chạy; giữ ảnh MES mới.

Firefox 159 Windows crash khi Axe nằm trong worker chuỗi MES dài. Cùng lệnh đọc trực tiếp qua Playwright Node đạt đủ quy tắc ở hai viewport; progress HTML tối thiểu cũng không gây crash. Reload, tab mới, Axe legacy và thêm graphics preferences không giải quyết trong worker nên đã gỡ. Runner WCAG riêng dùng cùng browser, nối vào test-all -Browser và CI. Functional MES vẫn kiểm đủ ba engine. Chưa xác định root cause trong driver/worker; không khẳng định đã sửa Firefox.

Review còn sửa SQL nguồn thiếu khoảng trắng, lỗi trạm/quyền CSV thiếu dòng vật lý/cột và audit event trỏ sai trang. Pending create/station chỉ giải phóng khi lỗi nghiệp vụ xác định chứng minh yêu cầu không được ghi; timeout/5xx, conflict giao dịch chung hoặc lỗi quyền vẫn giữ UUID để đối chiếu.

Phạm vi MES local đã hoàn tất và tài liệu bàn giao đã đồng bộ. Trạm PLC/scanner thật, tải MES lớn, screen reader thủ công và production chưa được kiểm chứng. [Hướng dẫn](MES_GUIDE.md) · [API](MES_API.md) · [Kế hoạch](MES_IMPLEMENTATION_PLAN.md).
