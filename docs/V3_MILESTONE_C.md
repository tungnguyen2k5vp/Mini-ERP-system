# V3 C · Hoạch định tồn kho và quy đổi đơn vị

Nghiệm thu local 28/11/2026: code đã nối vào API/UI, kiểm thử hồi quy và review giao diện hoàn tất. D–G được theo dõi riêng. Không reset DB hay sửa các giao dịch lịch sử. Các thay đổi trước phiên, đặc biệt hướng dẫn vai trò, vẫn giữ nguyên.

## Hoạch định và đề xuất mua

Mở **Kho vận → Hoạch định tồn kho**. Lọc SKU, kho, danh mục, nhà cung cấp, mức thiếu và kỳ dự báo (tối đa 365 ngày). Mỗi SKU/kho hiển thị thời điểm chốt, đơn vị cơ sở, số liệu và nguồn đơn hàng. Khi chưa có chính sách, hệ thống chỉ cảnh báo theo tồn tối thiểu danh mục; không suy đoán nhu cầu mua từ dữ liệu thiếu.

Chính sách có minimum/maximum/safety/reorder/target, lead days, MOQ, purchase multiple, preferred supplier, active và rowversion. Thứ tự kiểm tra: minimum ≤ reorder, safety ≤ reorder ≤ target ≤ maximum; số lượng không âm, tối đa 4 số thập phân; MOQ và bội số dương, MOQ sau làm tròn không vượt maximum. `Inventory.Plan` quản lý chính sách; muốn tạo PO nháp cần thêm `Purchasing.Create`. Các API đọc cần `Inventory.View`, không trả giá mua.

`Available = OnHand − Reserved`. `UnreservedDemand` cộng phần còn phải giao chưa được giữ của từng SO đã duyệt/đang giao trong kỳ. `Projected = Available + Incoming − UnreservedDemand`. Tất cả reserved, kể cả đơn sau kỳ, tiếp tục giữ hàng ngoài available. Remainder = ordered − fulfilled; hàng trả đã cộng vào tồn vật lý, không tự mở lại nhu cầu trên PO/SO cũ. Ngày kỳ gồm cả ngày cuối theo UTC+07:00; đơn chưa biết ngày được tính và hiển thị rõ.

PO đã duyệt/nhận một phần đến hạn là Incoming. PO nháp/chờ duyệt/yêu cầu sửa do hoạch định tạo được theo dõi riêng là lượng mua đã có kế hoạch. PO do hoạch định tạo đã duyệt nhưng về sau kỳ cũng tiếp tục nằm trong coverage riêng đó, tránh đề xuất mua lại khi chuyển từ nháp sang duyệt. Khi đến kỳ, chuyển sang Incoming và không đếm đôi. Đơn đóng/hủy/từ chối không che nhu cầu mới.

Nếu projected ≤ reorder, tính khoảng thiếu đến target sau khi trừ coverage. Chỉ khoảng thiếu dương mới áp MOQ và làm tròn lên theo purchase multiple. Nếu dự kiến vượt maximum thì chặn đề xuất để người dùng sửa chính sách. Không tự dự báo doanh số hay đặt hàng với nhà cung cấp.

Chọn tối đa 50 đề xuất. Server so lại rowversion chính sách và lượng đề xuất trong cùng giao dịch SERIALIZABLE, kiểm tra nguồn còn hiệu lực rồi nhóm theo nhà cung cấp + kho + ngày nhận dự kiến. Không gộp hàng lead 1 ngày và 30 ngày vào ngày sớm nhất. `PlanningBatch` liên kết nguồn và các PO; tạo toàn bộ nhóm hoặc rollback toàn bộ. RequestId + hash nội dung + actor chống tạo trùng; retry trả đúng đơn đã tạo trước khi đọc số liệu mới. Không tự gửi duyệt/duyệt hay thay đổi stock khi lập nháp.

## Quy đổi đơn vị

**Sản phẩm → Quy cách & đơn vị** quản lý tối đa 20 đơn vị bổ sung. Đơn vị cơ sở có hệ số 1 ngầm định, không sửa qua registry. Quy cách có rowversion, active và factor > 0 đến 4 số thập phân. Không đổi base unit khi đã có đơn/phiếu kho/quy cách/chính sách, vì điều đó sẽ diễn giải lại các số lượng đã lưu.

Line input thêm `UnitId` tùy chọn. Có UnitId thì Quantity/UnitPrice/UnitCost là số người dùng nhập theo đơn vị đó; bỏ UnitId giữ nguyên hợp đồng base của V2/B. API response vẫn giữ Quantity/UnitPrice/UnitCost theo base, thêm selected/base IDs, unit name, factor, entered quantity/price/cost. Bản ghi cũ để null, không backfill. Base quantity = entered quantity × factor phải biểu diễn chính xác với 4 số thập phân và nằm trong giới hạn hiện có; không âm với receipt/issue, count cho phép 0, adjustment có dấu.

Tiền chứng từ tính trên số lượng/đơn giá nhập. Ví dụ 1 gói = 3 cái, giá gói 1 VND: Quantity base 3, UnitPrice base 0,3333, NetAmount 1; nhận lần lượt 1 cái tạo tiền 0,33 + 0,34 + 0,33. Moving average/stock ledger tiếp tục dùng giá vốn base làm tròn 4 chữ số theo phương pháp hiện hành, không đổi phương pháp định giá lịch sử. Giá dương quy đổi thành 0 ở độ chính xác base bị từ chối.

Đơn/quy cách trên chứng từ đã lập được giữ khi sửa nội dung khác. Báo giá chấp nhận chuyển SO bằng factor đã chốt, kể cả registry thay đổi/ngừng dùng. Copy báo giá định giá lại theo cùng đơn vị được chọn và registry hiện hành; đơn vị đã ngừng dùng báo lỗi, không tự hiểu 2 thùng thành 2 chai. Fulfillment hiện UI nhập base; API cũng cho chọn base hoặc quy cách đã chốt trên đơn bằng frozen factor. Phiếu kho phát sinh, trả/đảo giữ unit facts; hidden cost edits giữ giá vốn base do server sở hữu, không chia hệ số thêm một lần.

Bảng giá chọn đúng unit và factor đã ghi nhận, ngưỡng tính trên lượng nhập của unit đó. Thay factor làm tier cũ ngừng áp dụng cho quy cách mới đến khi quản lý chọn hệ số hiện hành và kiểm tra lại giá. Fallback = giá danh mục base × factor, làm tròn 4 chữ số. Preview token bao phủ cả factor/unit/source/reference/applied price. Giá trên phiếu nhận cùng quy cách của PO sao chép nguyên entered price, không tái dựng 1,00 thành 0,9999 từ giá base đã làm tròn.

## API, schema và bằng chứng

- `GET /inventory/planning`, `/options`, `/{warehouseId}/{productId}`; detail có source pagination. `PUT /.../policy`; `POST /inventory/planning/purchase-drafts`.
- `GET /products/{id}/units`, `PUT /products/{id}/units/{unitId}`; quản lý cần Catalog.Update, đọc theo module hiện có. Stock/order/quotation line inputs thêm UnitId, không đổi nghĩa legacy khi bỏ trống.
- Migration 11 `20261128091049_InventoryPlanningAndUnits`: inventory policies/batches/source links, catalog ProductUnits, factor trên price tiers, nullable entered-unit snapshots, restrictive FKs và checks. Audit Before/After mở rộng 16.000 ký tự để giữ factor trong toàn bộ tier snapshots; không cắt lịch sử. Down chặn nếu có dữ liệu cần giữ.
- `.work/v3/c-history-before.txt`/`c-history-after.txt`: nâng cấp browser DB giữ nguyên các trường/hash lịch sử đã đo. SQL integration DB `MiniErp_Test_V3_C_20261128`; bản cài mới `MiniErp_Test_V3_C_Clean_20261128`. Không dùng DB production.
- `.work/v3/c-final-sql.log`: 24 unit + 99 integration/application đạt, 1 capacity opt-in bỏ qua. Bản cài mới sau bổ sung ca biên (`c-clean-sql.log`) đạt 24 unit + 101 integration/application, 1 capacity opt-in bỏ qua. `c-planning-security.log`: 5/5 ca planning, gồm kiểm tra tài khoản audit-only không thấy giá trị policy/batch và nhận 403 từ planning endpoints.
- `.work/v3/c-planning-debug.log`: Chromium planning đạt, có retry mất response, stale policy và coverage. Lượt browser ban đầu dừng do exact label locator của select, đã sửa sang accessible combobox. Không vô hiệu hóa test hay thay nghiệp vụ.
- `.work/v3/c-chromium.log`: 32/32 luồng toàn hệ thống đạt. `c-verified-browser.log`: 6/6 ca C trên Chrome/Firefox/WebKit đạt. Frontend typecheck/lint/build và 8 Vitest đạt; EF không có model changes chưa migration. Form/list/detail có ảnh 1280/390, Axe không có violation ở phạm vi kiểm tra, không overflow. Sau finding về đơn vị trên giá, order/quote/stock/tier hiển thị `VND / [đơn vị]` với accessible description. `c-price-basis.log` đạt 3/3 engine; reviewer độc lập xác nhận finding đã giải quyết, verdict **ship**. Reviewer dùng ảnh/source, không tự thao tác trình duyệt.
- Review kiến trúc sửa coverage sau duyệt ngoài kỳ, nhóm PO sai ngày, masking audit chính sách/batch và các lỗi frozen units/costs. Mỗi finding có regression SQL cụ thể; không dùng UI ẩn nút để thay authorization server.

Giới hạn khi bàn giao C: chưa xác minh scanner/camera/lô/hạn dùng (mốc D), chưa thêm dự báo thống kê khi không có dữ liệu, chưa triển khai production hay sử dụng AI trả phí.
