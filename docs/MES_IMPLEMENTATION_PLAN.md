# MES và chất lượng · kế hoạch triển khai

Ngày 30/11/2026; nền `main@c20856c`, nhánh `feature/mes-quality`. Người dùng đã chọn giao diện **theo lệnh sản xuất → chọn serial → thao tác công đoạn**, đồng thời yêu cầu dùng subagents và kiểm chứng chất lượng. Tài liệu này là hợp đồng triển khai; trạng thái và kết quả thực tế được cập nhật ở cuối.

## 1. Phạm vi và tiêu chí chấp nhận

| Nhóm | Chức năng cần hoàn thành | Bằng chứng nghiệm thu |
| --- | --- | --- |
| Lệnh sản xuất | Chọn sản phẩm, nhập danh sách serial, tạo nháp, phát hành, hủy có lý do trước khi có sự kiện, tự hoàn tất khi đóng gói đủ | API và UI thật; rowversion, retry tạo lệnh, trạng thái sai bị từ chối |
| Serial | Mã duy nhất toàn hệ thống, giữ số 0 đầu, chuẩn hóa ASCII chữ hoa; tra lịch sử riêng | Không trùng khi tạo song song; trace giữ mọi lần FAIL/PASS |
| Công đoạn | Lắp ráp → Kiểm tra → Đóng gói | Không bỏ qua bước, không ghi lại bước đã PASS, FAIL ở nguyên bước để làm/kiểm tra lại |
| Trạm giả lập | Ghi PASS/FAIL qua API có xác thực và UI; UUID sự kiện giữ qua retry | UUID/nội dung cũ không tạo thêm lần thử; UUID đổi nội dung bị conflict |
| CSV | Mẫu UTF-8, tối đa 1 MiB/500 dòng; báo lỗi dòng/cột, nhập trong một transaction | Sai một dòng rollback toàn bộ; duplicate API/CSV không tăng lượt; kiểm tra quyền mọi trạm |
| Chất lượng | WIP tại thời điểm chốt; FPY từng công đoạn; pass theo mọi lượt; phân bố lần thử; drill-down sự kiện | Đối chiếu độc lập với bộ 10 serial và các ca qua ranh giới ngày/kiểm tra lại |
| Vận hành | Phân quyền, hướng dẫn ba vai trò mới, runtime SQL grants, additive migration | Kiểm tra deny API, audit redaction, upgrade/history và quyền runtime thật |

MES lần này theo dõi thực thi và chất lượng. Không tự ghi sổ xuất nguyên liệu, nhập thành phẩm, giá vốn, BOM hoặc MRP; không sửa sổ kho/tài chính cũ. Ba công đoạn cố định, chưa có vòng quay về công đoạn đã PASS; khi cần rework liên công đoạn phải bổ sung phiên bản route và chính sách chất lượng riêng.

## 2. Quy tắc nghiệp vụ

1. Lệnh: Draft → Released → Completed; Cancelled chỉ từ Draft/Released khi chưa có bất kỳ sự kiện nào. Hủy cần lý do. Không xóa lệnh/serial/sự kiện. Chuyển trạng thái cần rowversion; retry chuyển đúng trạng thái không ghi thêm audit.
2. Tạo lệnh nhận request UUID, sản phẩm đang hoạt động và 1–1.000 serial khác nhau. Số lượng kế hoạch bằng số serial; mỗi serial tương ứng một sản phẩm. Snapshot SKU/tên/đơn vị và đóng băng danh sách sau tạo. Serial được giữ duy nhất kể cả khi lệnh bị hủy để không tái sử dụng danh tính lịch sử.
3. Mã serial 1–64 ký tự ASCII chữ/số hoặc `- _ . /`; trim + uppercase invariant. Giữ số 0 đầu. Tên sản phẩm hiển thị theo snapshot; thay danh mục sau này không đổi lệnh cũ.
4. Trạm cố định: `ASSEMBLY-01` (Lắp ráp), `INSPECTION-01` (Kiểm tra), `PACKAGING-01` (Đóng gói). Stage do server suy ra từ trạm; không tin stage client.
5. PASS chuyển đúng một bước; FAIL giữ ở bước đó và tăng số lần thử. Mỗi bước tối đa 100 lần thử. Serial đóng gói PASS kết thúc; không gửi thêm kết quả lên serial đã xong.
6. UUID sự kiện duy nhất toàn hệ thống. Hash gồm lệnh, actor và nội dung chuẩn hóa, không gồm kiểu gửi API/CSV. Cùng UUID/hash trả sự kiện gốc; khác hash trả 409. Sự kiện cũ không bị thay đổi bởi retry sau khi lệnh hoàn tất/hủy hoặc mất kết nối.
7. Mỗi sự kiện có số thứ tự serial và số lần thử tại bước, thời gian trạm và thời gian server ghi nhận. Thời gian trạm trống dùng thời gian server; marker trống giữ trong hash để retry ổn định. Nếu có, cần ISO-8601 có timezone, chuẩn hóa UTC, không trước phát hành/sự kiện trước và không quá 5 phút trong tương lai. Báo cáo dùng thời gian ghi nhận của server, không suy đoán thứ tự từ đồng hồ trạm.
8. CSV một lệnh, giữ thứ tự dòng. UUID trùng cùng nội dung có thể xuất hiện trong file và chỉ ghi một lần. Sai route/quyền/thời gian/dữ liệu ở bất cứ dòng nào không để lại sự kiện, trạng thái hay audit của file đó.

## 3. Dữ liệu và transaction

Ba bảng trong schema `mes`: ProductionOrders, Serials, Events. Lệnh có unique RequestId + hash + owner tạo, product FK và snapshot; serial có unique Code, trạng thái bước hiện tại/attempt/sequence và rowversion; event có UUID PK, composite serial/order FK, unique serial/sequence và serial/stage/attempt. Các FK lịch sử restrictive; check constraints giữ enum, count, thời gian, outcome và giới hạn chuỗi. Events chỉ append, không có endpoint sửa/xóa.

Khóa UUID sự kiện theo thứ tự tăng dần trước khóa lệnh. Mọi ghi một lệnh dùng cùng transaction-owned application lock theo order ID; CSV chỉ ghi một lệnh nên không có chu kỳ khóa nhiều lệnh. Tạo lệnh khóa request trước khi kiểm tra replay và giữ khóa sản phẩm/serial cần thiết. Unique constraints là bảo vệ cuối cho serial/request/event cạnh tranh. Ghi event, cập nhật serial/lệnh và audit cùng transaction; rollback giải phóng EF tracking bằng DocumentTransaction. Đọc nhiều phần detail/history/report dùng snapshot đọc nhất quán hoặc Serializable như các báo cáo hiện có. Không giữ transaction qua HTTP ngoài ứng dụng.

Migration14 chỉ thêm schema/bảng/index/constraints; không backfill hay sửa kho/tài chính. Down phải từ chối nếu sẽ bỏ lịch sử MES. Diễn tập nâng 13→14 trên DB riêng, so sánh fingerprint toàn bộ business tables cũ, kiểm tra model khớp schema. Không reset DB.

## 4. Công thức chất lượng

- Kỳ theo ngày Việt Nam, inclusive UI, chuyển sang `[FromUtc, UntilUtc)`; tối đa 367 ngày. Cutoff ngày hiện tại không vượt thời gian server. Lọc lệnh/sản phẩm áp dụng đồng nhất cho summary, nguồn và các công đoạn.
- **FPY** = số serial PASS ở **lần đầu toàn bộ lịch sử tại công đoạn** / số serial có lần đầu đó được ghi trong kỳ × 100. FAIL rồi PASS không sửa lại FPY. Không lấy lần đầu trong riêng kỳ làm lần đầu lịch sử.
- **Pass theo lượt** = số sự kiện PASS ghi trong kỳ / toàn bộ lượt PASS+FAIL trong kỳ × 100. Có thể khác FPY. Retest = attempt > 1. Mẫu số 0 trả null và UI ghi chưa có lượt.
- **WIP tại cutoff**: tất cả serial thuộc lệnh đã phát hành, chưa hủy tại cutoff và chưa đóng gói PASS ở thời điểm đó. Dùng sự kiện cuối theo sequence đã ghi trước cutoff; serial chưa có event ở Lắp ráp. WIP dùng lịch sử tích lũy tới cutoff, không chỉ sự kiện trong kỳ. Cột failed cho biết serial đang chờ làm/kiểm tra lại.
- Không cộng trạng thái hiện tại để gọi là WIP lịch sử; Source timestamps hiển thị riêng với thời gian ghi nhận. Drill-down giữ đúng bộ lọc, có stage/attempt/outcome/event UUID và liên kết trace.

## 5. API và phân quyền

Nhóm `/api/v1/mes`: options; bounded product-search không trả giá; orders list/create/detail/release/cancel; serial list/trace; POST một event; POST batch JSON; POST CSV; GET event UUID để đối chiếu retry; events list; quality report. Nội dung chi tiết ở `Application/Mes/MesContracts.cs`, route ở `Api/Mes/MesEndpoints.cs`.

Quyền độc lập: `Mes.View`, `Mes.Manage`, `Mes.Record`, `Mes.Inspect`, `Mes.Quality`. Mọi MES route đọc dữ liệu yêu cầu View. Manage thêm cho tạo/phát hành/hủy. Record dành Lắp ráp/Đóng gói; Inspect dành Kiểm tra. Báo cáo cần View+Quality; nhập batch cần quyền của mọi trạm xuất hiện. Không ẩn nút thay cho backend policy. Admin có mọi quyền theo cơ chế hiện có; ba vai trò mới: Production Planner (View/Manage/Quality), Production Operator (View/Record), Quality Inspector (View/Inspect/Quality). Không đổi grant cũ của các vai trò đã có.

Audit MES không xuất nội dung cho người chỉ có System.Audit mà thiếu Mes.View. Metadata audit giữ chính sách cũ; source links chỉ hiện khi có Mes.View. Runtime SQL cấp SELECT/INSERT/UPDATE lệnh và serial, SELECT/INSERT event, không UPDATE/DELETE event, không DELETE/DDL. Upload có byte/row/column limits, strict UTF-8, parse quoted CSV bằng thư viện .NET sẵn có, không SQL/HTML do client điều khiển.

## 6. Giao diện và dữ liệu mẫu

- MES chính là danh sách lệnh với tìm kiếm/trạng thái, nút tạo đúng quyền; form sản phẩm autocomplete và serial mỗi dòng, kiểm tra số dòng/trùng trước lưu.
- Chi tiết lệnh có trạng thái, bước tiếp theo, số xong/WIP/FAIL; bảng serial phân trang và tra nhanh. Chọn serial mở lịch sử đủ lần thử; form trạm chỉ cho thao tác hợp lệ theo quyền nhưng API vẫn kiểm tra route.
- Form giữ event UUID và nội dung khi phản hồi không rõ; có kiểm tra GET/retry cùng UUID, không tự tạo UUID mới sau timeout. CSV giải thích atomic import, tải mẫu, hiển thị created/duplicate/error dòng rõ ràng.
- Báo cáo chất lượng có bộ lọc ngày/lệnh/sản phẩm, cutoff/công thức hiển thị, bảng FPY và pass theo lượt đặt cạnh nhau, WIP theo bước và breakdown attempt; drill-down tới sự kiện/serial. Pine/neutral, shared components, keyboard, error/loading/empty states, desktop/mobile.
- Demo 10 serial: 6 serial toàn PASS; serial7 QA FAIL→PASS rồi đóng gói; serial8 QA FAIL còn chờ; serial9 đã lắp ráp chờ kiểm tra; serial10 chưa chạy. Kết quả: 25 sự kiện, 7 hoàn tất, 3 WIP (1 Lắp ráp, 2 Kiểm tra), QA FPY 6/8 = 75%; QA pass theo lượt 7/9 ≈ 77,7778%, 1 retest. Dữ liệu tạo qua service/API thật và có CSV/expected JSON để tái hiện.

## 7. Phân công và cổng nghiệm thu

| Phần | Chủ trì | Thứ tự và kiểm tra |
| --- | --- | --- |
| Hợp đồng, tích hợp API/CSV, quality, docs | Root | Chốt DTO/quy tắc trước các agent; ghép code và điều phối build |
| Domain + MesModel + MesService | Backend subagent | State machine, replay, locks, snapshots, paging; không tự build khi nhóm đang ghi |
| UI order-first + roles/help + E2E | UI subagent | Theo DTO đã chốt; đọc Impeccable, giữ hệ thống hiện có; chụp UI sau tích hợp |
| Review kiến trúc/security và test độc lập | Reviewer/test subagent | Tìm lỗi khả thi, đối chiếu FPY/WIP/retest, CSV rollback/concurrency/quyền; tách reviewer khỏi người viết phần đó |

Nghiệm thu: unit transitions/normalization; SQL integration cạnh tranh serial/event, replay/hash, route FAIL/retest, stale version, unauthorized stages, CSV multiline/quotes/invalid UTF-8/duplicate/conflict/rollback; report fixture/cutoff/cancellation/first-before-period; migration/history và runtime grants. Frontend typecheck/lint/Vitest/build; E2E hành trình đủ bước trên Chromium/Firefox/WebKit, desktop/mobile Axe/overflow, review ảnh độc lập. Chỉ một build/test SQL nặng tại một thời điểm; không chạy recovery/benchmark cạnh tranh browser.

## 8. Tiến độ

- [x] Khảo sát baseline và xác nhận chưa có MES/quality.
- [x] Người dùng chọn màn hình theo lệnh, cho phép chia subagents.
- [x] Tạo nhánh riêng; chốt kế hoạch/rule/acceptance và phân công.
- [x] Backend, API/CSV, report, UI và demo qua API thật.
- [x] Migration 14; diễn tập restore 13→14 và preview, toàn bộ fingerprints nghiệp vụ cũ khớp; CHECKDB đạt.
- [x] Debug/Release build (0 warning/error), 27 unit + 143 integration pass, 1 capacity opt-in skip; frontend typecheck/lint/10 Vitest/build đạt.
- [x] Seed 10 serial/25 event; chạy lại trả 25 duplicate; FPY 75%, pass theo lượt 77,7778%, WIP 3.
- [x] MES 9/9 trên ba engine; WCAG/overflow 36/36 đủ 2.0/2.1 A/AA, 10 ảnh desktop/mobile và review độc lập. Runner Axe tách riêng do crash trong worker Firefox, nối test-all/CI và giữ toàn bộ rule.
- [x] Cả 98 ca ERP cũ có lượt đạt qua các run/rerun lưu đầy đủ. Planning timeout không đổi SQL/timeout; test báo giá chờ chuyển trạng thái trước nhập lý do. Ảnh baseline phục hồi nguyên bytes. [Chi tiết](MES_VERIFICATION.md).
- [x] SQL runtime probe: trích đúng 13 GRANT của provisioner; DML/read/applock đạt, chín lệnh cấm bị từ chối và dữ liệu/principal probe rollback sạch. Sửa harness rollback trước REVERT khi transaction đã doomed; không mở rộng grants.
- [x] Nghiệm thu local và đồng bộ tài liệu bàn giao; giới hạn thực tế ở MES_VERIFICATION.

Chưa push/merge/deploy phần MES. Không cài dependency mới hay dùng dịch vụ trả phí. Khi tiếp tục phiên mới, đọc tài liệu này cùng PROJECT_STATUS/TASKS/NEXT_STEPS để làm tiếp đúng phần còn lại.
