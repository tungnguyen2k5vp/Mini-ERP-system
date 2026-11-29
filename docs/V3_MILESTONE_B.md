# V3 B · Báo giá, bảng giá và chiết khấu

Checkpoint 28/11/2026. Phạm vi này bổ sung vào V2, giữ nguyên modular monolith .NET 10 / SQL Server / React. A có bằng chứng riêng trong [V3_MILESTONE_A](V3_MILESTONE_A.md). C–G chưa triển khai.

## Chức năng và cách thử

Mở http://localhost:5186. **Bảng giá** cho phép quản lý giá chung, giá riêng khách hàng và giá nhóm khách hàng; thêm các bậc số lượng, hiệu lực ngày, độ ưu tiên, bật/tắt và xem nhật ký. Nhóm khách hàng có danh sách thành viên và phiên bản riêng. **Báo giá → Lập báo giá** tự chọn giá theo khách hàng/ngày/số lượng, hiển thị nguồn giá, tính chiết khấu phía server và in bằng trình duyệt. Đây là dữ liệu demo/test, không gửi email ra ngoài.

| Bước | Quyền và quy tắc |
| --- | --- |
| Lập/sửa nháp, gửi duyệt | `Sales.Create`; chỉ sửa Draft/RevisionRequested, so sánh rowversion |
| PendingApproval → Approved/Rejected/RevisionRequested | `Sales.Approve`; giữ kiểm tra người lập/sửa/gửi duyệt và ngưỡng giá trị của V2 |
| Approved → Sent → Accepted | `Sales.Create`; chỉ ghi nhận thao tác với khách hàng |
| Accepted → Converted | `Sales.Create` + `Sales.View`; đúng hạn, đúng phiên bản; một báo giá chỉ có một SO |
| Hủy | `Sales.Cancel`; cần lý do; không hủy Converted/Rejected/Cancelled |
| Giá khác giá tham chiếu | `Pricing.OverridePrice`; không dùng quyền này để bỏ qua quy trình duyệt |
| Tổng chiết khấu dòng/chứng từ trên 10% giá trị trước chiết khấu | `Pricing.ApproveDiscount` và lý do khi duyệt |
| Quản lý bảng giá/nhóm/thành viên | `Pricing.Manage`; quyền riêng, mặc định chỉ Administrator |
| Đọc bảng giá/metadata nhóm | `Sales.View` hoặc `Pricing.Manage`; thành viên nhóm chỉ cho `Pricing.Manage` |

Hết hạn là trạng thái hiệu lực theo ngày nghiệp vụ UTC+07:00. Một báo giá được yêu cầu sửa trở lại Draft sau khi lưu. Chuyển đổi tạo SO **nháp**, không giữ hàng, không phát sinh công nợ; SO tiếp tục qua duyệt, kiểm tra tín dụng và ghi sổ bình thường. Liên kết hai chiều có trên báo giá và SO; SO nhận từ báo giá không dùng trình sửa nháp tổng quát.

## Chọn giá và bảo toàn thỏa thuận

Chỉ xét bảng đang bật, đúng sản phẩm/đơn vị cơ sở, ngày phát hành nằm trong khoảng hiệu lực (bao gồm cả hai đầu) và số lượng đạt ngưỡng. Thứ tự cố định: khách hàng riêng → nhóm khách hàng → giá chung; trong cùng phạm vi: Priority giảm dần → ngưỡng số lượng giảm dần → ngày bắt đầu mới hơn → mã bảng giá tăng dần theo so sánh nhị phân → ID. Khách hàng có thể thuộc nhiều nhóm. Không có giá phù hợp thì dùng `Product.SalePrice`; giá 0 là hợp lệ.

Mỗi dòng báo giá lưu đơn giá áp dụng, giá tham chiếu, ID/mã/nguồn bảng giá, SKU/tên, đơn vị và hệ số. Sửa ghi chú/chiết khấu trên cùng khách hàng, ngày, sản phẩm và số lượng giữ các snapshot đó. Đổi các khóa thương mại hoặc bấm **Dùng giá hiện hành** sẽ định giá lại. Nhân bản luôn dùng quy tắc hiện hành cho mọi vai trò, không tự sao chép giá sửa thủ công.

Preview trả token so sánh giá áp dụng/tham chiếu/nguồn/đơn vị. Form gửi token cùng kỳ vọng đơn giá/đơn vị; lưu thất bại với `409 pricing_changed` nếu cơ sở tính vừa thay đổi. Người dùng tính lại và kiểm tra trước khi gửi tiếp. Token không cấp quyền sửa giá. Danh tính yêu cầu tạo chỉ phụ thuộc nội dung người dùng nhập, không phụ thuộc preview: mất phản hồi sau commit rồi tính lại giá vẫn trả báo giá đã tạo, không tạo bản thứ hai.

Giới hạn hiện tại: mỗi bảng tối đa 20 bậc giá, mỗi nhóm tối đa 30 khách hàng, một lần định giá tối đa 50 sản phẩm khác nhau. Các giới hạn giữ toàn bộ before/after audit trong 4.000 ký tự. B dùng đơn vị cơ sở, hệ số 1; chọn thùng/hộp và quy đổi thuộc C. Bảng lưu đơn vị của mức giá; đổi đơn vị danh mục không làm mức giá cũ bị hiểu theo đơn vị mới. Không đổi đơn vị cơ sở của sản phẩm đã có dòng đơn mua/bán hoặc phiếu kho; tạo SKU mới khi cần. Báo giá chưa chuyển đơn có đơn vị khác hiện tại phải phát hành/duyệt lại trước khi chuyển.

Có thể tắt bảng/nhóm chứa tham chiếu đã ngừng hoạt động khi giữ nguyên bậc giá/phạm vi hoặc thành viên. Thay nội dung vẫn phải qua kiểm tra tham chiếu; không xóa cứng bảng/nhóm đã có lịch sử.

## Tiền, giao dịch và cạnh tranh

Tiền dùng decimal. Làm tròn tổng từng dòng đến hai số thập phân; chiết khấu dòng theo phần trăm trước, số tiền sau. Chiết khấu chứng từ phần trăm rồi số tiền trên tổng sau chiết khấu dòng. Phân bổ chiết khấu chứng từ bằng chênh lệch tổng tích lũy theo thứ tự ProductId cố định, giữ đúng tổng đến đồng xu cuối cùng. Giao/trả một phần dùng chênh lệch tích lũy từ net amount snapshot; SQL UDF `orders.PriceAtQuantity` và Domain dùng cùng thuật toán cents/ticks nguyên, không suy ra đơn giá trung bình để phân bổ tiền.

Quotation-to-SO khóa `UPDLOCK,HOLDLOCK` báo giá và tạo SO/audit/snapshot trong một transaction. Unique nullable `Orders.SourceQuotationId` là ràng buộc cuối. Retry/đua chuyển đổi trả cùng SO. Unit guard giữ khóa sản phẩm đến commit; sửa sản phẩm khóa độc quyền trước khi kiểm tra nơi đã dùng. Bảng giá/nhóm dùng khóa ứng dụng độc quyền khi sửa, chia sẻ khi định giá; đọc khách hàng/sản phẩm/đơn vị giữ khóa đến hết giao dịch. Lỗi giữa chừng rollback và xóa trạng thái EF tracked đã được chấp nhận cục bộ.

Create có hash nội dung gốc + người lập. Copy có hash lệnh nguồn ID/phiên bản + người lập và kiểm tra replay trước khi đọc giá/ngày/nguồn mới. Payload tạo báo giá có giá tường minh giữ cách hash trước đó. Giới hạn nâng cấp: copy tạo bằng bản thử migration 9 cũ không lưu ID/phiên bản nguồn trong hash; retry lệnh đó có thể trả 409. Đối chiếu bản đã tạo bằng RequestId, không đổi RequestId để thử lại một thao tác chưa rõ kết quả.

Các trường tiền mới trên phản hồi mua hàng được che theo quyền hiện có. Audit bảng giá chỉ hiện giá trị cho người xem Sales hoặc quản lý Pricing; thành viên nhóm chỉ hiện cho quản lý Pricing. Không audit token xác thực hay secret. Form không mất dữ liệu do refetch, lỗi mạng, validation, xung đột phiên bản hay từ chối điều hướng; reload bỏ thay đổi cần xác nhận rõ ràng.

## Schema và file chính

- `20261128035645_QuotationPricing`: Quotations/QuotationLines, snapshot nullable cho OrderLines, liên kết nguồn và điều khoản giao/thu tiền, UDF phân bổ chính xác.
- `20261128074232_PriceLists`: PriceLists/PriceTiers/CustomerGroups/CustomerGroupMembers, FK đúng loại customer/unit, snapshot nguồn nullable trên quote/SO. Không backfill hay tính lại lịch sử. Down chặn khi có dữ liệu cần giữ.
- Domain/Application: `Orders/CommercialPricing.cs`, `Quotation.cs`, `Pricing.cs`, `QuotationContracts.cs`, `PricingContracts.cs`.
- Infrastructure: `Orders/QuotationService.cs`, `PricingService.cs`, hai cấu hình EF tương ứng; Order/CreditExposure/Finance/Reporting dùng snapshot tiền mới nhưng giữ null của dòng cũ.
- API: `Orders/QuotationEndpoints.cs`, `PricingEndpoints.cs`; frontend: `features/quotations/`, `features/pricing/`; regression: `QuotationTests`, `PricingTests`, `CommercialPricingTests`, `e2e/quotations.spec.ts`, `e2e/pricing.spec.ts`.

API chi tiết và quyền xem ở [API_DOCUMENTATION](API_DOCUMENTATION.md) và [API_PERMISSION_MATRIX](API_PERMISSION_MATRIX.md).

## Bằng chứng tại checkpoint

- `.work/v3/pricing-final-sql.log`: 23 unit + 91 ca integration/application đạt; 1 capacity opt-in bỏ qua. Chu trình báo giá 3 VND giảm 2,99 VND giữ 0,01 VND qua giao/trả từng phần, thu/hoàn tiền, retry và đảo thu/hoàn; không lệch đối soát.
- `.work/v3/pricing-reviewed-sql.log`: 12 ca SQL quotation/pricing và 9 unit thuộc filter đạt. Lượt full trước đó có một assertion sai do code đã chuẩn hóa chữ hoa; đã sửa assertion và chạy lại full suite đạt, không đổi nghiệp vụ để né lỗi.
- `.work/v3/pricing-browser-final.log`: 9/9 Chrome/Firefox/WebKit đạt; lượt đầu 8/9 do timeout đăng nhập đầu Chrome, giữ log `.work/v3/pricing-browser-first.log`.
- `.work/v3/pricing-preview.log`, `pricing-history-before.txt`, `pricing-history-after.txt`: migration trên `MiniErp_Test_V3_Browser_20261127` giữ nguyên 12 nguồn lịch sử đã đo và hash quote headers/lines, order pricing cũ. Database SQL tích hợp: `MiniErp_Test_V3_Quotation_20261128`.
- Frontend: lint, typecheck, build và 8 Vitest đạt, chạy lại sau sửa mobile vẫn đạt. Detector pricing/quotation: `[]` trong `.work/v3/pricing-impeccable.json`. Full Chromium 30/30 trong `regression-chromium.log`; sau sửa mobile chạy lại B 9/9 ba engines (`pricing-mobile-finish.log`). Reviewer chấm hai sửa UI resolved, disposition **ship** ở phạm vi hai finding; linked-source được test browser, chưa được reviewer tự thao tác. [Chi tiết review](TEST_REPORT.md).
- Cài mới: `MiniErp_Test_V3_PricingClean_20261128` tự áp đủ 10 migrations, 23 unit + 91 integration/application đạt, 1 capacity opt-in bỏ qua; `pricing-clean-sql.log`. `dotnet-ef migrations has-pending-model-changes` trả không có thay đổi chưa migration.
- Ảnh thật: [bảng giá desktop](screenshots/v3-b-pricing-1280.png), [mobile](screenshots/v3-b-pricing-390.png), [báo giá desktop](screenshots/v3-b-quotation-1280.png), [mobile](screenshots/v3-b-quotation-390.png), [PDF in thật](screenshots/v3-b-quotation.pdf).

Chưa có benchmark riêng cho resolver bảng giá, production deployment hoặc capacity rerun tại B. Warning EF về decimal trong khóa PriceTier là cảnh báo thiết kế: model/migration đều `decimal(19,4)` và đầu vào từ chối quá 4 số thập phân; không tắt cảnh báo hay đổi schema để giấu nó. Chuẩn bị C từ chính sách SKU/kho, phép tính projected inventory và unit conversion; không gộp batch/expiry hay AI vào B.
