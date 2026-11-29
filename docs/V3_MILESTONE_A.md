# V3 A · Technical Hardening · 28/11/2026

## Đã triển khai

- Order/stock autocomplete dùng API phân trang, tối đa 50 kết quả, SKU chính xác ưu tiên, prefix/tên/danh mục, 350 ms debounce, AbortSignal, keyboard, empty/error/retry và cache 30 giây. Nhãn sản phẩm đã chọn trong form sửa lấy từ chứng từ; tra ID riêng cho phép hiển thị sản phẩm ngừng hoạt động nhưng đường ghi vẫn kiểm tra active.
- `/orders/options?includeProducts=false` giữ shape hợp đồng và bỏ query sản phẩm. Form/danh sách mới dùng nhánh này. Hai API mảng cũ còn để tương thích client ngoài; full order options phát `Deprecation: true`.
- Trusted For/Proto headers xử lý trước rate limiter/auth, một hop, kiểm tra symmetry. Không cấu hình trust thì tắt forwarding. Nginx ghi đè header client, chỉ IP Nginx trong mạng edge được API tin.
- Web Locks phối hợp cookie POST giữa tab, giữ rotation/HttpOnly/server validation. Reauthentication ẩn route và giữ form trong bộ nhớ tab cho cùng tài khoản; đổi tài khoản remount và xóa cache. Không lưu token/nháp vào localStorage.
- Audit catalog/quyền lưu JSON Before/After/ChangedFields, request/correlation; timeline, actor/entity/date/search filters và source link theo quyền. System.Audit không mở quyền giá mua/hạn mức hay Catalog.View. Không serialize password/token/security stamp. Legacy free-text còn trong SQL; API mới chỉ trả metadata nếu không xác định được quyền của nội dung cũ.
- OrderForm và options hook tách khỏi trang đơn; giữ query keys, API contracts, create request identity và rowversion. Không tách các file khác chỉ để giảm số dòng.

## Kết quả thực tế

| Kiểm tra | Kết quả / bằng chứng |
| --- | --- |
| Baseline | 14 unit + 75 integration SQL + 4 Vitest; `.work/v3/baseline-sql/` |
| Sau hardening | 14 unit + 79 integration/application cases đạt; benchmark opt-in được bỏ qua trong regression thường và đã chạy riêng; `.work/v3/final-security/` |
| Frontend | Lint, typecheck, production build, 7 Vitest đạt; `final-*.log` |
| Chromium regression | 27/27 đạt; `verified-chromium.log` |
| Cross-browser regression | 31/32 đạt trước khi sửa bài test logout đua refresh lúc mở tab; 15/15 ca V3 đạt sau sửa trên Chromium/Firefox/WebKit; `verified-cross.log`, `verified-sessions.log` |
| Capacity | 10.000/100.000 sản phẩm; 20 mẫu/API sau 2 warmups; [số đo và giới hạn](SQL_PERFORMANCE.md), `.work/v3/capacity/results.json` |
| Migration | Migration 8 `20261127153550_StructuredAudit`; 12 nhóm lịch sử cùng cost/workflow hashes giữ nguyên; `history-before.txt`, `history-after.txt` |
| Nginx/Compose | Schema Compose và `nginx -t` hợp lệ; login/rotation/logout/revoked JWT, cookie HttpOnly/SameSite/no-store đạt; 22 lượt đổi IP header vẫn bị rate limit; `proxy-result.json` |
| Giao diện | Đã xem ảnh thật desktop/mobile; các ca browser kiểm tra overflow và axe. Detector Impeccable trả `[]`; `impeccable.json` |

DB regression: `MiniErp_Test_V3_20261127`; web localhost:5186: `MiniErp_Test_V3_Browser_20261127`; capacity: `MiniErp_Test_V3_Performance_20261127_2320`. Containers thử thuộc `minierp-v3-verify`, dùng image sẵn với publish mới mount vào, chỉ localhost:5188; đã dừng sau phép thử, giữ SQL volume. Không push GitHub, không deploy production, không sửa Codex/9router hay dữ liệu ERP cũ.

Nginx edge mặc định `10.236.86.0/28`, proxy `.2`, API `.3`. Các biến `ERP_EDGE_SUBNET`, `ERP_PROXY_IP`, `ERP_API_IP` phải thay đồng bộ nếu xung đột; chọn subnet riêng cho Compose projects chạy đồng thời. Subnet 172.30 ban đầu trùng dự án khác; network dự án đó được giữ nguyên.

## Giới hạn và tiếp tục

- Đây là kiểm tra localhost, không xác nhận HTTPS/production certificates/load-balancer nhiều tầng, thiết bị quét thật hoặc screen reader thủ công.
- Trình duyệt không có Web Locks vẫn dùng refresh theo từng tab; không tuyên bố đã giải quyết đua nhiều tab ở đó. Reload/đóng tab không khôi phục nháp.
- Name substring search/count vẫn cần đọc dữ liệu; đo p95 226,59 ms ở 100.000 dòng. Độ trễ hiển thị browser theo hai mức dataset chưa có phân phối đo riêng. API legacy vẫn không giới hạn cho client cũ.
- Audit Before/After mới bao phủ catalog và quyền. Timeline thao tác chứng từ/duyệt/đảo cũ tiếp tục giữ actor/reason; bản diff đầy đủ mọi dòng chứng từ chưa có.
- Migration chỉ mở rộng/add nullable. Down từ chối nếu đã có structured audit để tránh mất dữ liệu; rollback ứng dụng giữ schema mở rộng. Không reset DB.
- Checkpoint tiếp theo đã triển khai [B: quotation/pricing](V3_MILESTONE_B.md), gồm snapshot tiền, phân bổ số lẻ, trạng thái, quyền và conversion transaction. C–G vẫn chưa triển khai.
