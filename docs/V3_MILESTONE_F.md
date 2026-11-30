# V3 F · Trợ lý ERP chỉ đọc

Nghiệm thu local ngày 28/11/2026. Có backend, giao diện, lịch sử riêng tư, nguồn dữ liệu và kiểm thử. **Dịch vụ AI đang tắt/chưa cấu hình; không gọi provider trả phí và không xác minh phản hồi từ provider thật.** Người dùng vẫn mở được hướng dẫn theo quyền của mình. Không thay đổi Codex hoặc 9router.

## Chức năng

- `/tro-ly`: ba chế độ hướng dẫn, kinh doanh và kho; lịch sử phân trang, hội thoại mới, câu hỏi gợi ý và bộ lọc đúng từng chủ đề.
- Hướng dẫn bán/mua hàng, chứng từ kho, phê duyệt, công nợ, hoạch định, quy cách, lô, báo cáo và quyền truy cập. Mỗi nguồn có ID, phiên bản, đoạn trích và trang đọc có kiểm tra quyền.
- Kinh doanh: doanh thu, so sánh hai kỳ liền kề cùng độ dài, sản phẩm bán chạy, tuổi nợ, đơn mua trễ và đơn còn phải giao. Số liệu đến từ các application service đã có.
- Kho: thiếu hàng và đề xuất, chậm luân chuyển, so sánh kho, biến động theo kỳ, tồn vượt mức tối đa đang cấu hình và đối soát. Dư tồn được lọc trong SQL trước phân trang; thiếu chính sách không được coi là có ngưỡng. Số lượng ghi rõ đơn vị cơ sở thật.
- Khi provider được cấu hình riêng: gửi câu hỏi, dừng, sao chép, đánh giá hữu ích và kiểm tra lại yêu cầu đã gửi khi mất kết nối. Không tự gửi lại một yêu cầu có kết quả chưa rõ.

Mọi kết quả có kỳ, thời điểm chốt, giả định, bảng số liệu backend và liên kết nội bộ giữ bộ lọc. Chủ đề không hỗ trợ một bộ lọc sẽ từ chối thay vì bỏ qua. Không có tạo chứng từ, duyệt, ghi kho hay thanh toán từ trợ lý.

## Quyền, hạn mức và giao dịch

Conversation/Turn chỉ thuộc chủ sở hữu; ID tài khoản khác trả 404. Tiêu đề cố định theo chế độ/ngày, không lấy từ câu hỏi. Lịch sử, replay, nguồn, feedback và câu trả lời cuối kiểm tra lại toàn bộ quyền đã góp phần tạo lượt hỏi. Thu hồi quyền ẩn cả câu hỏi, lời giải thích, bảng, ID/tên nguồn và đánh giá. API luôn `no-store`; frontend xóa cache khi đổi người dùng.

Nguồn allowlist gọi typed read services, không SQL tùy ý, filesystem, URL hay công cụ do model chọn. Quyền dữ liệu được áp dụng trước khi tạo context. Không gửi transcript cũ chưa tái kiểm tra. Provider nhận dữ liệu dưới dạng context; nguồn không thể cấp quyền hoặc yêu cầu hành động mới.

Request ID/hash bảo vệ một lần dispatch: cùng ID/nội dung trả lượt đã lưu; khác nội dung trả 409. SQL application lock `MiniErp.AssistantQuota` giữ chỗ trước HTTP; không giữ transaction trong thời gian gọi provider. Chuyển Running và attempted timestamp commit trước dispatch. Stop dùng cập nhật có điều kiện và hủy HttpClient; phản hồi muộn không ghi đè trạng thái đã dừng/hết hạn. Timeout hoặc dispatch chưa rõ giữ khoản dự phòng, không retry tự động.

Mỗi người dùng tối đa 100 hội thoại và 1.000 lượt được lưu/ngày Việt Nam, kể cả khi provider tắt. Khi bật còn có quota người/ngày, toàn hệ thống/ngày, người/phút và ngân sách USD. Ngày quota giữ theo thời điểm tiếp nhận, không chuyển sang ngày mới khi HTTP đi qua nửa đêm. Usage vượt giới hạn tạo budget anomaly; chi phí vượt `decimal(24,8)` lưu actual null, giữ dự phòng và chặn dispatch tiếp theo trong ngày, không ghi số tiền giả.

Provider HTTPS chỉ cấu hình ở server; key không xuất log/UI. Không redirect, cookie, retry/fallback tự động. Có timeout 15–60 giây, input byte/token cap, max completion tokens và response cap 65.536 bytes. Validate cấu hình ngay khi bật. Provider chỉ trả `{explanation,citationIds}`; ID lạ, HTML, URL, nội dung quá dài hoặc sai cấu trúc bị từ chối. Bảng tài chính vẫn là kết quả backend, không lấy phép tính của model làm số liệu có thẩm quyền. Không dùng streaming: lưu trạng thái và đối chiếu request ID phục vụ kết nối lại an toàn.

## Schema và hợp đồng

Migration 13: `20261128135953_ReadOnlyAssistant`. Hai bảng `assistant.Conversations` / `assistant.Turns`, restrictive owner/turn FKs, unique conversation/request, indexes và check constraints. Downgrade từ chối bỏ lịch sử hoặc khoản dự phòng đã lưu. `has-pending-model-changes` xác nhận model khớp migration.

`/api/v1/assistant` có status, knowledge/sources, danh sách/tạo/đọc conversation, gửi/đọc turn, đọc theo request ID, stop và feedback. Mọi route yêu cầu đăng nhập và rate limit 120/IP/phút. Xem [API](API_DOCUMENTATION.md) và [ma trận quyền](API_PERMISSION_MATRIX.md).

File chính: `Application/Assistant`, `Domain/Assistant`, `Infrastructure/Assistant`, `Api/Assistant`, `frontend/src/features/assistant` và hai lớp `AssistantTests` / `AssistantEvidenceTests`.

## Kết quả xác minh

- `.work/v3/f-sql-reviewed-final.log`: **24 unit + 131 integration/application passed; 0 failed; 1 capacity opt-in skipped**. Có ownership/revocation, citations sai, quota đồng thời, request replay/conflict, stop/timeout/late response, admission day, extreme usage, giới hạn tạo hội thoại, report parity và dư tồn sau trang đầu.
- `.work/v3/f-browser.log`: **9/9 passed** trên Chromium/Firefox/WebKit. Hai ca/engine dùng API thật cho disabled/history/tài liệu và ownership/quyền. Ca còn lại ghi rõ mocked transport, chỉ xác minh reconnect/feedback; không chứng minh provider thật.
- Frontend typecheck, lint, production build và **10 Vitest passed**. Hai cảnh báo annotation từ Zod được ghi nhận; build thành công.
- Migration13 diễn tập trên `MiniErp_Test_V3_Browser_20261127`: hashes/counts commercial, unit, barcode và lot history trước/sau giữ nguyên (`f-history-*`, `f-warehouse-history-*`, `f-preview.log`). Không reset DB hay sửa ledger.
- Sáu ảnh thật 1280/390: Axe WCAG A/AA và overflow checks đạt; root xem desktop/mobile; reviewer độc lập chốt **ship** cho trạng thái chưa cấu hình.

[Desktop](screenshots/v3-f-assistant-disabled-1280.png) · [Lịch sử mobile](screenshots/v3-f-assistant-history-390.png) · [Hướng dẫn mobile](screenshots/v3-f-assistant-knowledge-390.png).

Lượt đầu `f-sql-reviewed.log` dừng ở import thiếu trong test mới; đã sửa và chạy lại thành công, không coi lượt lỗi là pass. Không kiểm thử nhà cung cấp AI thật, streaming, model billing reconciliation ngoài ứng dụng hay manual screen reader. Mốc G tiếp tục kiểm tra cấu hình runtime, recovery, bảo mật và hồ sơ portfolio.
