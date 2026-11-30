# Giải thích thiết kế MiniErp

- **Vì sao .NET và SQL Server?** ASP.NET Core cung cấp pipeline HTTP và Identity. SQL Server cung cấp transaction, rowversion, stored procedure và execution plan cho nghiệp vụ kho.
- **Vì sao modular monolith?** Tồn kho, trạng thái phiếu và nhật ký cần cùng ranh giới transaction. Một tiến trình đủ cho các module hiện tại.
- **Clean Architecture ở đâu?** StockBalance và StockDocument ở Domain. DTO và quyền ở Application. EF, Identity và Dapper ở Infrastructure. API sở hữu HTTP và cấu hình.
- **Vì sao EF Core lẫn Dapper?** StockService theo dõi và lưu đồ thị thay đổi. InventoryReport gọi procedure tham số hóa và nhận hai tập kết quả bằng Dapper.
- **Làm sao chặn xuất vượt tồn?** StockBalance.Issue so sánh lượng xuất với OnHand trừ Reserved. SQL CHECK và rowversion bảo vệ lần ghi. Hai yêu cầu xuất 8 khi tồn 10 cho một thành công và một xung đột trong InventoryTests.
- **Transaction bắt đầu ở đâu?** StockService.PostAsync mở transaction, đọc phiếu, kiểm tra số dư rồi lưu phiếu, số dư, ledger và audit trước commit.
- **Làm sao ngăn ghi sổ hai lần?** RequestId duy nhất bảo vệ tạo nháp. Phiếu đã ghi sổ trả lại số liệu hiện tại. Ledger chỉ có một dòng trên mỗi bộ phiếu, kho, sản phẩm.
- **Tính giá vốn thế nào?** StockBalance.Receive tính trung bình gia quyền và làm tròn 4 chữ số thập phân. StockMovement lưu giá vốn từng lần ghi sổ. Chuyển kho dùng đơn giá xuất của kho nguồn.
- **Đảo phiếu với điều kiện nào?** Chứng từ gốc phải còn là biến động mới nhất trên từng vị trí bị tác động. Chứng từ đảo khôi phục giá vốn trước đó và tham chiếu phiếu gốc.
- **Làm sao phân quyền và thu hồi phiên?** Policy đọc quyền hiện hành từ Identity. Khi khóa hoặc đổi quyền tài khoản, security stamp mới làm JWT và refresh phiên cũ mất hiệu lực.
- **Index dựa vào đâu?** SKU duy nhất cần cả tra cứu và chặn trùng. Ledger kiểm tra chuyển động gần nhất bằng thứ tự kho, sản phẩm và ID.
- **Chống SQL injection thế nào?** EF tạo tham số cho truy vấn LINQ. Dapper truyền tham số của procedure. Sort dùng danh sách cột cho phép.
- **Kiểm thử nghiệp vụ ở đâu?** InventoryTests chạy qua WebApplicationFactory và MiniErp_Test. Playwright dùng trình duyệt thật và API thật. StockBalanceTests kiểm tra công thức.
- **Khó khăn thực tế?** Windows khóa DLL của Kestrel. Chạy từ thư mục .work/api-run giúp build được khi phiên xem trước còn chạy.
- **Tại sao số phải thu khác số tiền đã giao hàng?** Phiếu giao làm phát sinh hóa đơn, phiếu trả lập chứng từ giảm. Số phải thu còn lại tính sau bù trừ và phân bổ tiền. Chỉ được hoàn số tiền thực thu tương ứng theo đơn.
- **Bài tập và câu hỏi dựa vào đâu?** Các bộ câu hỏi liên hệ trực tiếp với entity, truy vấn, API và kiểm thử của hệ thống. [Câu hỏi C#, SQL, React và 50 bài SQL](README.md)

## Câu hỏi bảo vệ V3

### Báo giá giữ giá đã thỏa thuận và chỉ tạo một đơn bán bằng cách nào?

- **Trả lời ngắn.** Lưu snapshot giá, nguồn giá và chiết khấu trên báo giá. Khóa giao dịch khi chuyển báo giá đã được chấp nhận để các lần gửi lại trả về cùng đơn bán nháp.
- **Giải thích.** Giá tự động ưu tiên khách hàng, nhóm rồi bảng giá chung. Lúc lưu, máy chủ kiểm tra giá và nguồn mà người dùng đã xem. Khi chuyển, đơn nhận số tiền đã chốt và vẫn qua quy trình duyệt tín dụng thông thường.
- **Ví dụ.** Hai yêu cầu chuyển đồng thời tạo đúng một đơn nháp. Các lần giao và trả từng phần dùng chênh lệch giữa hai giá trị lũy kế đã làm tròn để khớp tổng tiền. [Dịch vụ báo giá](../../backend/src/MiniErp.Infrastructure/Orders/QuotationService.cs) · [Dịch vụ giá](../../backend/src/MiniErp.Infrastructure/Orders/PricingService.cs) · [Kiểm thử SQL](../../backend/tests/MiniErp.IntegrationTests/QuotationTests.cs)
- **Hỏi tiếp.** Nếu bảng giá đổi giữa lúc xem trước và bấm lưu, máy chủ yêu cầu người dùng xem lại khi điều kiện lưu đã thay đổi.
- **Lỗi thường gặp.** Tra bảng giá lại lúc chuyển đơn hoặc làm tròn từng lần giao độc lập khiến tổng lệch giá đã chốt.
- **Đánh đổi.** Snapshot tăng dữ liệu lưu trữ và khóa tuần tự hóa các lượt chuyển cùng báo giá.

### Vì sao dòng chứng từ lưu hệ số quy đổi?

- **Trả lời ngắn.** Hệ số đã lưu cho biết số lượng cơ sở của giao dịch và vẫn dùng được khi đơn vị bán ngừng hoạt động.
- **Giải thích.** Dòng chứng từ giữ đơn vị nhập, hệ số và lượng cơ sở. Kho cập nhật theo lượng cơ sở. Giá và số lượng hiển thị trên chứng từ vẫn có ngữ cảnh của lúc giao dịch.
- **Ví dụ.** Báo giá đã lưu 1 gói với hệ số 3 vẫn chuyển thành 3 đơn vị cơ sở sau khi ngừng dùng đơn vị gói. Bậc giá công bố lại dùng hệ số mới là 5. [Dịch vụ đơn vị tính](../../backend/src/MiniErp.Infrastructure/Catalog/ProductUnitService.cs) · [Kiểm thử SQL](../../backend/tests/MiniErp.IntegrationTests/UnitOfMeasureTests.cs)
- **Hỏi tiếp.** Dòng báo giá cũ chỉ có đơn vị cơ sở giữ nguyên đơn vị đã ghi khi người dùng sửa ghi chú.
- **Lỗi thường gặp.** Nhân số lượng của chứng từ cũ với hệ số hiện tại trong danh mục.
- **Đánh đổi.** Lưu thêm ngữ cảnh trên mỗi dòng để tái lập chứng từ và đối soát kho.

### FEFO ảnh hưởng ra sao đến lô xuất và giá vốn?

- **Trả lời ngắn.** FEFO chọn lô còn đủ điều kiện theo hạn sớm nhất. Giá vốn dùng bình quân gia quyền của SKU tại kho.
- **Giải thích.** Chọn lô theo hạn rồi ID ổn định, đồng thời bảo vệ lượng đã giữ chỗ. Ghi biến động lô và tồn kho trong cùng giao dịch. Đường trả hàng truy về lượng còn lại trên lô nguồn.
- **Ví dụ.** Khi chuyển kho, hệ thống lấy lô hợp lệ sắp hết hạn trước và hạch toán theo bình quân của kho xuất. Hai lượt lấy hàng cạnh tranh không thể cùng lấy vượt tồn lô. [Dịch vụ lô](../../backend/src/MiniErp.Infrastructure/Inventory/LotService.cs) · [Kiểm thử SQL](../../backend/tests/MiniErp.IntegrationTests/LotTests.cs)
- **Hỏi tiếp.** Bật quản lý lô yêu cầu tồn và giữ chỗ bằng 0 ở mọi kho, đồng thời xử lý hết đơn mở và phiếu kho còn sửa được.
- **Lỗi thường gặp.** Lấy giá nhập của lô FEFO làm giá vốn xuất kho.
- **Đánh đổi.** Có truy vết vật lý đến lô, với sổ giá vốn theo SKU và kho.

### BI xử lý giá vốn lịch sử và quyền xuất Excel thế nào?

- **Trả lời ngắn.** Dùng giá vốn đã lưu cho từng dòng. Với hóa đơn cũ thiếu giá vốn dòng, chỉ áp dụng tổng giá vốn khi phạm vi lọc chứa đủ các dòng của hóa đơn.
- **Giải thích.** Phạm vi chỉ chứa một phần hóa đơn thiếu dữ liệu sẽ hiển thị giá vốn và lợi nhuận chưa xác định. Workbook lấy dữ liệu đã chiếu theo bộ lọc và quyền hiện hành. Quyền tài chính cũng chi phối liên kết đến hóa đơn.
- **Ví dụ.** Lọc một SKU trong hóa đơn cũ gồm nhiều SKU vẫn hiển thị doanh thu của SKU đó. Giá vốn để trống nếu chỉ có tổng của hóa đơn. Nhãn do người dùng nhập được ghi dưới dạng văn bản trong XLSX. [Phân tích bán hàng](../../backend/src/MiniErp.Infrastructure/Reporting/SalesAnalysis.cs) · [Kiểm thử giá vốn lịch sử](../../backend/tests/MiniErp.IntegrationTests/SalesAnalysisTests.cs) · [Kiểm thử workbook](../../backend/tests/MiniErp.IntegrationTests/BiWorkbookTests.cs)
- **Hỏi tiếp.** Khi thiếu quyền xem báo cáo nhạy cảm, máy chủ bỏ trường tài chính trước khi tạo bảng, dữ liệu chi tiết và workbook.
- **Lỗi thường gặp.** Phân bổ chi phí lịch sử theo tỷ trọng doanh thu hoặc chỉ ẩn cột ở React.
- **Đánh đổi.** Chấp nhận ô trống khi dấu vết lịch sử thiếu, giữ số liệu có thể đối soát.

### Trợ lý lấy số liệu và giữ quyền truy cập bằng cách nào?

- **Trả lời ngắn.** API giới hạn ở các ý định cố định, gọi dịch vụ đọc có kiểu dữ liệu rõ ràng và kiểm tra quyền hiện hành. Mô hình chỉ có thể giải thích số liệu và dẫn nguồn được cấp.
- **Giải thích.** Máy chủ tạo bảng số liệu và nguồn theo kỳ, phạm vi và quyền. Khi có nhà cung cấp, máy chủ giữ chỗ hạn mức trước khi gọi và kiểm tra ID trích dẫn khi nhận kết quả. Quyền được kiểm tra lại khi mở nguồn, lịch sử hoặc gửi lại yêu cầu. Mô hình không có đường ghi chứng từ.
- **Ví dụ.** Khi thu hồi quyền báo cáo nhạy cảm, lượt lịch sử dựa trên dữ liệu đó bị ẩn. Bản xem trước đang tắt nhà cung cấp vẫn cho đọc mục hướng dẫn được phép. [Dịch vụ bằng chứng](../../backend/src/MiniErp.Infrastructure/Assistant/AssistantEvidence.cs) · [Điều phối yêu cầu](../../backend/src/MiniErp.Infrastructure/Assistant/AssistantService.cs) · [Kiểm thử quyền và nhà cung cấp mô phỏng](../../backend/tests/MiniErp.IntegrationTests/AssistantTests.cs)
- **Hỏi tiếp.** Nếu hết thời gian chờ sau khi đã gửi, lượt ở trạng thái chưa rõ kết quả và giữ chỗ chi phí. Gửi lại cùng ID không phát sinh lần gọi thứ hai.
- **Lỗi thường gặp.** Dùng câu hỏi để sinh SQL tùy ý hoặc chuyển toàn bộ lịch sử cũ vào ngữ cảnh mô hình.
- **Đánh đổi.** Phạm vi câu hỏi hẹp hơn để phép tính, quyền truy cập và nguồn đều kiểm tra được ở máy chủ.
