# V3 G · Nghiệm thu, vận hành và portfolio

Cập nhật 29/11/2026. G đã bàn giao local sau A–F, gồm chuẩn bị vận hành, kiểm chứng và portfolio; không triển khai production, tạo cloud resources hay gọi AI trả phí. Lượt hồi quy cuối đạt **98/98** trên ba engine; xem [test report](TEST_REPORT.md).

## Bảo mật và quyền runtime

Review source theo authentication/session, quyền module/trường nhạy cảm, IDOR, SQL parameters, React text rendering, CSRF/CORS, upload/Excel, cache/export, logging và trợ lý. Phát hiện mới được sửa: route theo ID đơn trả 403 cho module không được phép và 404 cho ID không tồn tại, cho phép dò sự tồn tại. Hiện cả hai trả `404 order_missing`; với đơn được xem nhưng thiếu quyền hành động vẫn 403. Grant hành động riêng vẫn có hiệu lực, không bắt buộc thêm View ngoài hợp đồng cũ. Ca hồi quy kiểm tra cả quyền tạo/submit riêng và sales credit exposure.

Lượt SQL G riêng chạy `SecurityBoundaryTests|OrderTests|OrderCreditTests`: **24 passed, 0 failed, 0 skipped**, gồm ca mới (`g-security-orders.log`). Unit assembly không có ca khớp bộ lọc này; không đếm nó là một lượt unit pass. F đã chạy đầy đủ **24 unit + 131 SQL/application passed**, 1 capacity opt-in skipped.

Ngày 28/11, npm audit báo 0 vulnerabilities ở mọi mức; NuGet báo không có vulnerable direct/transitive packages trong sáu project (`g-npm-audit.json`, `g-nuget-audit.json`). Kết quả là advisory tại thời điểm kiểm tra, không thay thế code review. Không đổi dependency để che kết quả.

`deploy/provision-runtime.sh` bổ sung SELECT/INSERT/UPDATE cho schema `assistant`, không DELETE/DDL. Probe dùng chính danh sách GRANT của provisioner, tạo user WITHOUT LOGIN trên **bản restore test**, EXECUTE AS, thử conversation/turn/feedback và transaction-owned applock. Probe xác nhận không có CREATE TABLE, UPDATE/DELETE finance/audit hoặc DELETE assistant; mọi DML/user/grants rollback. `g-runtime.log` thành công. Đây là kiểm chứng SQL database principal, không phải kết nối HTTP bằng SQL login trên production.

## Khôi phục và nâng cấp

`database/scripts/verify-restore.sql` dùng nguồn MiniErp development/test trên Developer Edition, COPY_ONLY/CHECKSUM/COMPRESSION, VERIFYONLY, tên DB/file đích ngẫu nhiên mới, không REPLACE hoặc DROP. CHECKDB có MAXDOP=2 để hạn chế cạnh tranh tài nguyên. Mới thêm `verify-v3-history.sql`: chỉ đọc mọi bảng catalog/inventory/orders/finance/audit/assistant và migration history theo khóa chính, xuất tên/count/SHA-256; không xuất dữ liệu hàng hay auth secrets.

- **Restore schema13**: `MiniErp_Test_V3_F_20261128` → `MiniErp_Test_Restore_4963717AA9C34A848264B26DEBC41977`. Backup checksum, VERIFYONLY, restore, CHECKDB và toàn bộ business fingerprints khớp. Bản này có 313 products, 479 movements, 281 orders và 391 invoices tại lúc probe; không phải dữ liệu benchmark preview.
- **Migration rehearsal**: restore nguồn migration8 `MiniErp_Test_V3_20261127` → `MiniErp_Test_Restore_84ACA7D17EA3486C976236369C4C728D`, sau đó áp dụng 9–13 trên bản sao. Các projection lịch sử chung, toàn bộ product rows và structured audit trước/sau khớp; CHECKDB đạt; latest `20261128135953_ReadOnlyAssistant`.
- Cả hai bản sao và backup được giữ lại. Không reset nguồn, chạy downgrade mất dữ liệu, sửa ledger hoặc xóa DB cũ. Evidence: `g-recovery.json`, `g-history-{source,restored}.txt`, `g-restore.log`, `g-upgrade.json`, `g-upgrade-{before,after,checkdb}.txt` trong `.work/v3/`.

Runner restore ban đầu đọc sai chữ hoa trong tên GUID rồi dừng sau khi CHECKDB đã đạt; đã đối chiếu tiếp trên **chính bản restore đó**, không tạo dữ liệu thay thế hay bỏ qua so sánh. Không coi runner lỗi là một lượt nghiệm thu đầy đủ. EF phát cảnh báo decimal key của PriceTier trong diễn tập; model/migration cùng cấu hình `decimal(19,4)`, validation giới hạn bốn số lẻ, không thay precision hoặc dữ liệu để tắt cảnh báo.

## Hiệu năng và trình duyệt

`scripts/measure-v3-reads.ps1` dùng login bình thường, local HTTP pipeline + SQL thật, hai warmups và 20 mẫu/route; ghi bytes chưa nén và nearest-rank p50/p95. Không in bearer/cookie/password/body và không gửi turn AI. Provider phải đang tắt. Sáu tháng 29/05–29/11, mixed preview database có demo và fixtures thật; không phải capacity/load test. [Bảng số đo](SQL_PERFORMANCE.md).

BI warehouse p95 70,97 ms khi hệ thống yên; không tái hiện timeout trong ca Firefox chạy riêng với nguyên assert và thời gian chờ. Lượt full trước đó chạm memory-grant contention khi CHECKDB chạy song song trên instance, cho thấy các DB riêng vẫn chia sẻ bộ nhớ. Đã tách recovery khỏi browser/benchmark, không tăng timeout hay đổi SQL dựa trên suy đoán. Lượt full đầu còn phát hiện hai test chờ trang hồ sơ cũ sau login Warehouse Staff; đã cập nhật theo workspace kho hiện có, giữ kiểm tra che giá và lưu phiếu.

Các log lỗi vẫn giữ: `g-browser.log` (17 pass rồi một assertion điều hướng cũ), `g-browser-final.log` (44 pass rồi timeout BI), `g-bi-targeted.log` (1/1 pass khi yên). **`g-browser-quiet.log`: 98/98 passed trong 13,0 phút**, gồm 40 Chromium, 29 Firefox và 29 WebKit; không tăng timeout hoặc tự retry. Axe/responsive checks hiện có đạt. 29 baseline captures do regression tạo được lưu evidence rồi khôi phục bytes gốc; giữ nguyên ảnh V3 mới và thay đổi của người dùng.

Solution build cấu hình **Release** đạt **0 warnings, 0 errors** (`g-release-build.log`). Frontend typecheck/lint/10 Vitest/production build đã đạt trên mã F cuối; sau đó chỉ sửa hai assert điều hướng trong E2E để khớp workspace kho, được xác minh bởi lượt 98 ca. Không thay UI để chiều theo test.

## Cấu hình và tài liệu

Thêm `compose.production.yaml` riêng, `compose.migration.yaml`, nginx TLS config và hai env example rỗng dưới `deploy/`. Production runtime không seed/migrate/provision admin, không chứa SA hay publish SQL/API; dùng SQL external, certificate validation, môi trường Production, origin HTTPS, exact proxy trust, nonroot/read-only/cap drops và provider tắt. Migration dùng principal/env riêng. Config không phải một bản deploy sẵn hoặc bằng chứng đã chạy production.

Offline native Compose parsing/assertions và `bash -n`/LF check đạt. Docker daemon endpoint không có trong lượt kiểm tra ngày 29/11 nên **nginx/container startup và TLS chưa xác minh**. Không tự khởi động dịch vụ máy, tải image hay lấy cert để che giới hạn. Cần target có quyền riêng để kiểm tra SQL CA, PEM ownership, real HTTPS/proxy/cookie và backup/monitoring ở đó. [Deployment](DEPLOYMENT.md).

README Anh/Việt, workflows/ERD/API/quyền, mười Mermaid diagrams, ảnh thật A–F, demo 14 phút và phần bảo vệ dự án V3 đã cập nhật. Giữ bộ 50 C#/ASP.NET, 50 SQL Server, 25 React và 50 SQL exercises đã có; thêm [50 câu V3 chuyên sâu](interview/V3_50_QUESTIONS.md), mỗi câu đủ bảy mục và liên kết source thực tế. Đã xác minh thứ tự 1–50, toàn bộ 350 mục và đường dẫn. Local links, PNG/PDF headers và Mermaid fences đã kiểm tra; chưa render Mermaid bằng một renderer độc lập.

Giới hạn cần biết: real AI provider/billing, hardware scanner/camera/printer, manual screen reader, branded Safari hardware và production TLS/runtime chưa được kiểm chứng. Xem [known issues](KNOWN_ISSUES.md). Không merge/deploy trong nghiệm thu local; việc push GitHub thực hiện riêng khi người dùng yêu cầu. Thay đổi hướng dẫn vai trò có trước vẫn được giữ.
