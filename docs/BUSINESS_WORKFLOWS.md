# Business workflows

## V3 · Báo giá, quy cách và hoạch định

Lập báo giá với khách hàng, kho, ngày phát hành và hạn hiệu lực. Với SKU, đơn vị và số lượng đã chọn, hệ thống xét giá riêng, giá nhóm rồi giá chung. Trong cùng phạm vi, xét mức ưu tiên, ngưỡng số lượng, ngày bắt đầu và mã. Khi cần nhập giá khác giá tham chiếu, dùng quyền `Pricing.OverridePrice`. Báo giá giữ giá, nguồn, hệ số quy đổi và chiết khấu đã lưu. Chiết khấu trên ngưỡng cần quyền bổ sung và lý do duyệt. [Quy tắc giá và báo giá](V3_MILESTONE_B.md)

Gửi duyệt, duyệt, ghi nhận đã gửi, ghi nhận khách chấp nhận rồi tạo đơn bán. Cùng một báo giá chỉ sinh một đơn bán nháp. Đơn nguồn giữ giá trị và điều kiện đã chốt. Duyệt đơn sau đó mới kiểm tra hạn mức và giữ hàng. Tính tiền từng lần giao theo chênh lệch giá trị lũy kế để giao hết khớp đúng tổng đã thỏa thuận. [Trình tự chuyển đơn](diagrams/SEQUENCE_DIAGRAMS.md)

Chọn đơn vị nhập theo quy cách tại **Sản phẩm → Quy cách & đơn vị**. Stock ledger dùng số lượng cơ sở và chứng từ giữ cả lượng nhập cùng hệ số đã chốt. Tại **Hoạch định tồn kho**, lọc SKU/kho và kiểm tra chính sách, đơn mua đang về và nhu cầu bán chưa giữ. Hệ thống giữ riêng lượng mua đã có kế hoạch, áp số lượng đặt tối thiểu và bội số khi có chính sách. Bước tạo PO nháp kiểm tra lại đề xuất trong giao dịch; người có quyền vẫn gửi và duyệt PO theo quy trình mua. [Quy tắc và ca kiểm thử](V3_MILESTONE_C.md)

## V3 · Mã vạch và truy vết lô

Đăng ký mã trên trang sản phẩm và chọn quy cách. Mã phân biệt hoa/thường, giữ số 0 đầu và gắn với hệ số đã đăng ký. Quét kiểu bàn phím hoặc nhập mã, nhấn Enter trong phiếu nhập, xuất hoặc kiểm kê. Quét lặp cùng SKU và quy cách cộng một đơn vị nhập. Nếu mã đã ngừng dùng hoặc quy cách thay đổi, máy chủ từ chối và yêu cầu kiểm tra lại. [Đăng ký và sử dụng mã](V3_MILESTONE_D.md)

Bật quản lý lô khi SKU ở mọi kho có tồn và giữ hàng bằng 0, không có đơn mở hoặc phiếu nháp. Nhập mã lô, hạn dùng và số lượng cơ sở. Xuất, chuyển chọn lô còn hạn hết sớm theo FEFO; sổ kho và hóa đơn vẫn dùng giá vốn bình quân theo SKU/kho. Trả hàng theo đúng lô nguồn, kiểm kê từng lô, và đảo theo đúng dấu của biến động lô gốc. [Truy vết lô và các bước kiểm tra](V3_MILESTONE_D.md)

## V3 · Phân tích và trợ lý

Trong **Phân tích quản trị**, áp dụng kỳ và bộ lọc rồi mở nguồn của từng dòng. Doanh thu theo hóa đơn hoặc phiếu giảm đã ghi nhận, thực thu theo sự kiện thanh toán, còn giá trị đơn theo ngày lập. Dùng cùng bộ lọc khi tải Excel. Chỉ số tài chính và liên kết đến hóa đơn phụ thuộc quyền nguồn. [Định nghĩa và bộ lọc BI](V3_MILESTONE_E.md)

Trong **Trợ lý ERP**, mở tài liệu hướng dẫn hoặc xem lịch sử theo quyền. Khi dịch vụ AI được cấu hình, chọn chủ đề kinh doanh hoặc kho để nhận bảng số liệu có kỳ, thời điểm và liên kết nguồn khi phù hợp. Hệ thống kiểm tra lại quyền khi mở lịch sử hoặc nguồn. Bản xem trước đang tắt dịch vụ AI. [Giới hạn và kiểm thử trợ lý](V3_MILESTONE_F.md)

## Tín dụng, sao kê và sửa phiếu thu chi

Trước khi duyệt đơn bán, xem **Tín dụng hiện tại**: công nợ thuần dương theo từng đơn cộng cam kết đã duyệt nhưng chưa giao. Giao hàng chuyển cam kết sang công nợ hóa đơn, không cộng hai lần. Hạn mức 0 là không giới hạn; dự kiến bằng hạn mức vẫn hợp lệ. Vượt hạn mức dương cần quyền `Sales.OverrideCreditLimit`, lý do và các quyền duyệt hiện hành.

Sao kê chọn đối tác và ngày chốt Việt Nam. Đây là ảnh chụp công nợ tại mốc chốt, còn tín dụng luôn là số hiện tại và có thêm cam kết chưa lập hóa đơn. Một phiếu phân bổ nhiều hóa đơn có một dòng cho mỗi phân bổ; số tiền có dấu theo tác động lên nợ. Bù trừ hóa đơn giảm với hóa đơn cũ nhất trong cùng đơn/chiều công nợ. Dư cuối kỳ và quá hạn không phụ thuộc trang đang mở.

Phiếu thu chi sai được đảo toàn bộ bằng `Finance.Reverse` cùng `Finance.Post` và `Finance.View`. Nhập lý do; hệ thống giữ nguyên phiếu và phân bổ gốc, thêm lần đảo liên kết. Nếu còn tiền hoàn phụ thuộc khiến tiền thực của một đơn bị âm, đảo phiếu hoàn trước rồi mới đảo phiếu thu/chi. Không đảo dây chuyền tự động. Sau đó lập phiếu mới nếu cần phân bổ lại. Thời điểm ghi không được lùi trước hóa đơn, thanh toán hoặc lần đảo liên quan; sao kê trước lần đảo vẫn phản ánh phiếu gốc.

## Tracing discrepancies

Open **Báo cáo tồn kho → Đối soát hiện tại**, optionally choose a warehouse, then open a reported SKU to inspect that warehouse's movement history. Compare the ledger with on-hand, saved reservations and the remaining approved quantity. The inconsistent-line count also catches opposite errors that cancel in a position total.

Open **Công nợ & thanh toán → Đối soát**, choose receivables or payables and the closing business date. The first table compares accounting totals. The exceptions list checks individual fulfillment, invoice and allocation sources. Open a permitted source document from a row to investigate. A historical correction still uses the normal return, reversal or settlement workflow.

## Access

Sign in with a provisioned email and password. Administrators can create employees, assign roles and lock accounts. The API checks current permissions and records access changes. The personal profile shows current role grants and supports password changes.

## Master data

Create a category and unit before adding a product. Use the dedicated customer and supplier pages to record contacts and terms. Codes are unique by resource type and SKU is unique across products. Opening a record provides its current version. Saving a stale version prompts the operator to reload. Deactivation retains references from existing documents.

## Warehouse

Choose a document type and an active warehouse. Use distinct source and destination warehouses for a transfer. Adding a draft leaves stock unchanged. Post the draft to save the balance and ledger atomically. A posted issue consumes available stock. An inbound receipt updates moving-average cost and a transfer carries the source issue cost. An adjustment records a signed difference. A count records the physical count and checks the balance version captured when the draft was created.

A posted document remains in the ledger. To reverse it, open its detail and choose Đảo chứng từ. The API rejects reversal when later ledger activity exists for an affected balance. Successful reversal adds an inverse document, restores the prior average cost and links both records. Reposting an already posted document does not modify balances again.

## Orders and settlement

The order snapshots the agreed quantity and unit price per product. Submission and approval use the current order version. Sales approval reserves quantities per line. Partial shipment releases only what ships. Cancellation releases the remainder. Receipt or shipment checks the unfulfilled quantity and writes the order line, stock movement, balance, invoice and audit in a single database transaction.

A return is capped at the net quantity delivered and creates its own stock movement and credit. A correction reverses the latest eligible posting through its source order. Previous invoice and cash records remain available. See [settlement rules](FINANCE.md) for cash limits, credit offsets, refunds and aging.

## V2 · Quy trình duyệt và sửa chứng từ

| Chứng từ và trạng thái | Thao tác hợp lệ | Kết quả |
| --- | --- | --- |
| Đơn nháp | Sửa, gửi duyệt, hủy | Nháp, chờ duyệt, đã hủy |
| Đơn chờ duyệt | Duyệt, trả để sửa, từ chối, hủy | Đã duyệt, cần chỉnh sửa, bị từ chối, đã hủy |
| Đơn cần chỉnh sửa | Sửa nội dung, hủy | Nháp sau khi lưu thay đổi, hoặc đã hủy |
| Đơn đã duyệt | Nhận/giao hàng, hủy phần chưa thực hiện | Một phần, hoàn thành, hoặc đã hủy |
| Đơn thực hiện một phần | Nhận/giao tiếp, hủy phần còn lại | Một phần, hoàn thành, hoặc đã hủy và giải phóng phần giữ còn lại |
| Đơn hoàn thành hoặc đã hủy sau khi giao/nhận | Trả hàng hoặc đảo chứng từ đủ điều kiện | Ghi chứng từ và bút toán liên kết với nguồn |
| Đơn bị từ chối | Xem lịch sử | Kết thúc xét duyệt |
| Phiếu kho nháp độc lập | Sửa, ghi sổ, hủy | Nháp, đã ghi sổ, đã hủy |
| Phiếu kho đã ghi sổ | Đảo phiếu đủ điều kiện | Chứng từ đảo liên kết với bản gốc |
| Phiếu kho đã đảo hoặc đã hủy | Xem lịch sử | Kết thúc |

Các thao tác sửa, gửi và xét duyệt dùng phiên bản người dùng đang xem. Trả để sửa, từ chối và hủy phải ghi lý do. Việc duyệt đơn bán giữ hàng trong cùng giao dịch. Hủy đơn đã giao một phần giữ nguyên phiếu kho và hóa đơn đã ghi sổ.

Quyền duyệt theo loại đơn là điều kiện đầu tiên. Đơn do chính người duyệt lập, sửa nội dung gần nhất hoặc gửi duyệt cần thêm quyền `Orders.SelfApprove`. Với chứng từ cũ thiếu người lập trong nhật ký, quyền này cũng bắt buộc. Quản trị viên có quyền này theo cơ chế cấp quyền hiện hành. Các vai trò nghiệp vụ mặc định thực hiện duyệt chéo. Nếu doanh nghiệp cấu hình `Orders__ApprovalThresholdVnd`, tổng tiền từ đúng ngưỡng trở lên còn yêu cầu `Orders.ApproveAboveLimit`. Bỏ trống cấu hình sẽ chỉ xét quyền theo loại đơn và tác giả.

Ngày dự kiến là ngày nghiệp vụ Việt Nam. Đơn đã duyệt hoặc thực hiện một phần được cảnh báo trễ từ đầu ngày kế tiếp. Nhật ký dùng UTC và hiển thị người thực hiện theo tài khoản đã ghi nhận.
