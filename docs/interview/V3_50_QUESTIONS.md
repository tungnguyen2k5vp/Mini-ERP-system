# 50 câu hỏi chuyên sâu từ MiniErp V3

Mỗi câu gồm đáp án ngắn, giải thích, tình huống thực tế, mã liên quan, câu hỏi đào sâu, lỗi thường gặp và đánh đổi. Dùng cùng [demo 14 phút](../DEMO_GUIDE.md), [kiến trúc](../architecture/ARCHITECTURE.md) và [bằng chứng kiểm thử](../TEST_REPORT.md). Câu trả lời mô tả source hiện tại; số đo và kết quả nghiệm thu chỉ nằm trong test report. Nhà cung cấp AI đang tắt/chưa cấu hình; không coi test fake HTTP là tích hợp provider thật.

Bộ này bổ sung chiều sâu cho portfolio V3, giữ nguyên các bộ 50 C#/ASP.NET, 50 SQL Server, 25 React và 50 bài SQL đã có.

### 1. Vì sao MiniErp dùng kiến trúc modular monolith?

- **Trả lời ngắn.** Một API và một cơ sở dữ liệu phục vụ các phân hệ có trách nhiệm riêng.
- **Giải thích.** Orders điều phối đơn hàng, Inventory ghi sổ kho và Finance tạo hóa đơn nội bộ. Chúng chia sẻ giao dịch SQL khi một nghiệp vụ đụng nhiều phân hệ.
- **Ví dụ.** Một lần nhận hàng cập nhật số đã nhận, tồn kho, hóa đơn phải trả và audit.
- **Mã liên quan.** `OrderService.FulfillAsync` và đăng ký DI. [OrderService](../../backend/src/MiniErp.Infrastructure/Orders/OrderService.cs) · [Program](../../backend/src/MiniErp.Api/Program.cs)
- **Câu hỏi tiếp.** Điều kiện nào khiến bạn tách một phân hệ thành dịch vụ triển khai độc lập?
- **Lỗi thường gặp.** Cho API tự cập nhật bảng của từng phân hệ.
- **Đánh đổi.** Giao dịch đơn giản, nhưng các phân hệ cùng nhịp triển khai.

### 2. Đóng gói bất biến nghiệp vụ ở đâu?

- **Trả lời ngắn.** Đặt quy tắc số lượng và chuyển trạng thái trong đối tượng miền.
- **Giải thích.** `StockBalance` cung cấp thao tác giữ, nhập và xuất hàng. `TradeOrder` kiểm tra trạng thái trước khi chuyển bước. Service phối hợp quyền, khóa và nguồn dữ liệu.
- **Ví dụ.** `Reserve` từ chối số lượng vượt tồn khả dụng, kể cả khi API đã kiểm tra đầu vào.
- **Mã liên quan.** `StockBalance.Reserve`, `TradeOrder.Submit`. [StockRecords](../../backend/src/MiniErp.Domain/Inventory/StockRecords.cs) · [OrderRecords](../../backend/src/MiniErp.Domain/Orders/OrderRecords.cs)
- **Câu hỏi tiếp.** Bất biến nào còn cần ràng buộc trong SQL?
- **Lỗi thường gặp.** Gán thẳng trạng thái từ DTO.
- **Đánh đổi.** Phương thức miền dễ kiểm thử. Quy tắc nhiều bản ghi cần service và giao dịch.

### 3. Vì sao chọn decimal cho tiền và số lượng?

- **Trả lời ngắn.** `decimal` biểu diễn chính xác nhiều phân số thập phân thông dụng trong chứng từ.
- **Giải thích.** Số lượng và đơn giá thường lưu tối đa bốn chữ số thập phân. Số tiền tài chính có hai chữ số. Dùng cùng kiểu ở C# và SQL giúp kiểm soát các lần quy đổi và làm tròn.
- **Ví dụ.** Một thùng giá 1 với hệ số 3 có đơn giá cơ sở 0,3333 và tổng đã chốt là 1.
- **Mã liên quan.** `CaptureUnit` và ánh xạ `HasPrecision`. [OrderRecords](../../backend/src/MiniErp.Domain/Orders/OrderRecords.cs) · [OrderModel](../../backend/src/MiniErp.Infrastructure/Orders/OrderModel.cs)
- **Câu hỏi tiếp.** Khi nào phép nhân hai số hợp lệ vẫn vượt giới hạn nghiệp vụ?
- **Lỗi thường gặp.** Chuyển qua `double` trước khi tính.
- **Đánh đổi.** Độ chính xác hữu ích, nhưng phép chia vẫn cần quy tắc làm tròn.

### 4. MiniErp làm tròn ở bước nào?

- **Trả lời ngắn.** Làm tròn theo đại lượng tại bước nghiệp vụ tạo ra giá trị cần lưu.
- **Giải thích.** `Money.Round` dùng hai chữ số thập phân. Giá vốn bình quân trong `StockBalance.Receive` lưu bốn chữ số. Cả hai chọn `MidpointRounding.AwayFromZero`.
- **Ví dụ.** Giá vốn bình quân 1,23445 được ghi 1,2345. Số tiền 0,005 được làm tròn thành 0,01.
- **Mã liên quan.** `Money.Round` và `StockBalance.Receive`. [FinanceRecords](../../backend/src/MiniErp.Domain/Finance/FinanceRecords.cs) · [StockRecords](../../backend/src/MiniErp.Domain/Inventory/StockRecords.cs)
- **Câu hỏi tiếp.** Vì sao kết quả làm tròn tại điểm giữa có thể khác mặc định của Math.Round?
- **Lỗi thường gặp.** Làm tròn mọi biến trung gian về hai chữ số.
- **Đánh đổi.** Giá trị nhất quán, nhưng phải phân biệt đơn giá với thành tiền.

### 5. Giao nhận từng phần giữ đúng sai số làm tròn thế nào?

- **Trả lời ngắn.** Lấy chênh lệch giá trị lũy kế trước và sau lần thực hiện.
- **Giải thích.** `PricedQuantity` tính giá trị của số lượng lũy kế bằng tổng đã chốt hoặc quy tắc giá cũ. Service trừ hai mốc để lần cuối nhận đúng phần dư.
- **Ví dụ.** Test nhận ba lần, mỗi lần một đơn vị trên đơn tổng 1. Hóa đơn lần lượt là 0,33, 0,34 và 0,33.
- **Mã liên quan.** `CommercialPricing.Cumulative` và ca kiểm thử tổng hóa đơn. [CommercialPricing](../../backend/src/MiniErp.Domain/Orders/CommercialPricing.cs) · [UnitOfMeasureTests](../../backend/tests/MiniErp.IntegrationTests/UnitOfMeasureTests.cs)
- **Câu hỏi tiếp.** Khi đảo lần nhận giữa, cần lấy giá trị gốc từ đâu?
- **Lỗi thường gặp.** Tính và làm tròn từng lượng nhận độc lập.
- **Đánh đổi.** Đúng tổng, nhưng mỗi lần cần biết mốc lũy kế.

### 6. Thuộc tính init bảo vệ được điều gì?

- **Trả lời ngắn.** `init` giới hạn thời điểm gán trong mã C# thông thường.
- **Giải thích.** Mã gọi có thể gán khi khởi tạo đối tượng. Sau đó, trình biên dịch chặn phép gán thông thường. Tính toàn vẹn của dữ liệu đã ghi còn phụ thuộc luồng ghi và ràng buộc lưu trữ.
- **Ví dụ.** `StockLine` nhận `ProductId`, `UnitFactor` và số lượng nhập lúc tạo.
- **Mã liên quan.** `StockLine` và ánh xạ dòng chứng từ. [StockRecords](../../backend/src/MiniErp.Domain/Inventory/StockRecords.cs) · [InventoryModel](../../backend/src/MiniErp.Infrastructure/Inventory/InventoryModel.cs)
- **Câu hỏi tiếp.** Danh sách mutable bên trong đối tượng có `init` còn thay đổi được không?
- **Lỗi thường gặp.** Đồng nhất `init` với bất biến sâu hoặc khóa cột SQL.
- **Đánh đổi.** Ý định rõ, nhưng sửa nháp có thể phải thay dòng.

### 7. Vì sao API dùng record còn EF theo dõi entity riêng?

- **Trả lời ngắn.** Hai kiểu phục vụ hợp đồng truyền dữ liệu và vòng đời lưu trữ khác nhau.
- **Giải thích.** Positional record giúp khai báo DTO ngắn và hỗ trợ tạo biến thể bằng `with`. Entity chứa quan hệ, hành vi và trạng thái EF theo dõi.
- **Ví dụ.** `OrderInput` nhận đơn vị tùy chọn. `OrderLine` giữ lượng cơ sở cùng quy cách đã chốt, còn `OrderDetail` đưa dữ liệu ra API.
- **Mã liên quan.** `OrderInput`, `OrderDetail`, `OrderLine`. [OrderContracts](../../backend/src/MiniErp.Application/Orders/OrderContracts.cs) · [OrderRecords](../../backend/src/MiniErp.Domain/Orders/OrderRecords.cs)
- **Câu hỏi tiếp.** `with` sao chép mảng dòng đơn sâu hay nông?
- **Lỗi thường gặp.** Bind JSON trực tiếp vào entity có trường nhạy cảm.
- **Đánh đổi.** Thêm mã ánh xạ để hợp đồng API phát triển độc lập.

### 8. Trạng thái chứng từ được kiểm soát thế nào?

- **Trả lời ngắn.** Mỗi phương thức chuyển bước kiểm tra trạng thái nguồn hợp lệ.
- **Giải thích.** Miền quản lý vòng đời, còn service kiểm tra quyền, phiên bản và số lượng trước thao tác. Hàng trả có luồng riêng nên không mở lại nhu cầu giao.
- **Ví dụ.** Đơn nháp gửi duyệt sang `PendingApproval`. Đơn bị yêu cầu sửa phải cập nhật nội dung trước lần gửi lại.
- **Mã liên quan.** `TradeOrder` và xử lý chuyển bước trong `TransitionAsync`. [OrderRecords](../../backend/src/MiniErp.Domain/Orders/OrderRecords.cs) · [OrderService](../../backend/src/MiniErp.Infrastructure/Orders/OrderService.cs)
- **Câu hỏi tiếp.** Vì sao `RequireFulfillable` cho phép đơn hoàn tất trong một số nhánh?
- **Lỗi thường gặp.** Suy ra mọi thao tác được phép từ nhãn trạng thái.
- **Đánh đổi.** Chuyển bước rõ, nhưng cần kiểm thử từng đường vào.

### 9. Optimistic concurrency hoạt động ra sao với rowversion?

- **Trả lời ngắn.** EF kiểm tra phiên bản đã đọc khi thực hiện lệnh cập nhật.
- **Giải thích.** `IsRowVersion` đánh dấu token do SQL Server sinh. Nếu bản ghi thay đổi sau lần đọc, điều kiện UPDATE không khớp. EF báo xung đột để API trả 409.
- **Ví dụ.** Hai người sửa cùng một đơn nháp. Bản lưu sau bị từ chối khi dùng phiên bản cũ.
- **Mã liên quan.** Ánh xạ version và lỗi `DbUpdateConcurrencyException`. [OrderModel](../../backend/src/MiniErp.Infrastructure/Orders/OrderModel.cs) · [ApiErrors](../../backend/src/MiniErp.Api/ApiErrors.cs)
- **Câu hỏi tiếp.** Token của header bảo vệ sửa dòng bằng cơ chế nào?
- **Lỗi thường gặp.** Tự thay phiên bản của client bằng bản mới trước khi lưu.
- **Đánh đổi.** Tránh ghi đè âm thầm. Người dùng phải giải quyết xung đột.

### 10. Vì sao client vẫn phải gửi version?

- **Trả lời ngắn.** Version của client biểu thị bản dữ liệu người dùng đã xem.
- **Giải thích.** EF lấy phiên bản khi service tải entity. Nếu chỉ dựa vào lần đọc mới đó, một form cũ có thể ghi chồng nội dung đã đổi trước khi request đến.
- **Ví dụ.** `EditAsync` so phiên bản trong `OrderEditInput` với đơn hiện tại trước khi thay các dòng. Mỗi thao tác lưu lại phiên bản mới.
- **Mã liên quan.** `EditAsync`, `OrderEditInput`. [OrderService](../../backend/src/MiniErp.Infrastructure/Orders/OrderService.cs) · [OrderContracts](../../backend/src/MiniErp.Application/Orders/OrderContracts.cs)
- **Câu hỏi tiếp.** Khi gặp 409, làm sao giữ phần người dùng vừa nhập để đối chiếu?
- **Lỗi thường gặp.** Tải lại rồi tự gửi bản sửa cũ.
- **Đánh đổi.** Client quản lý thêm token để giữ ý định thao tác.

### 11. Base64 có ý nghĩa gì với rowversion?

- **Trả lời ngắn.** Base64 chuyển dãy byte phiên bản thành chuỗi an toàn để truyền qua JSON.
- **Giải thích.** API gửi token cho client giữ nguyên và gửi lại. SQL Server chịu trách nhiệm tạo giá trị mới. Phiên bản dùng để so khớp, còn danh tính và quyền đến từ phiên và chính sách.
- **Ví dụ.** `OrderRow.Version` lấy từ `Convert.ToBase64String` trên token của đơn.
- **Mã liên quan.** `OrderService.Row` và `OrderVersion`. [OrderService](../../backend/src/MiniErp.Infrastructure/Orders/OrderService.cs) · [OrderContracts](../../backend/src/MiniErp.Application/Orders/OrderContracts.cs)
- **Câu hỏi tiếp.** Audit lấy thời điểm sửa từ trường nào thay cho token?
- **Lỗi thường gặp.** Giải mã rồi coi số nhận được là thời gian UTC.
- **Đánh đổi.** Dễ vận chuyển, nhưng cần tài liệu hóa cách dùng token.

### 12. Vì sao duyệt đơn bán nhiều dòng là thao tác nguyên tử?

- **Trả lời ngắn.** Trạng thái, giữ hàng và audit nằm trong cùng giao dịch.
- **Giải thích.** `TransitionAsync` kiểm tra người duyệt, quyền bổ sung và tín dụng, rồi giữ hàng theo các dòng. Commit chỉ xảy ra sau khi toàn bộ bước thành công.
- **Ví dụ.** Test duyệt đơn có một SKU đủ hàng và một SKU thiếu. Sau lỗi, số giữ của SKU đầu vẫn bằng 0 và đơn còn chờ duyệt.
- **Mã liên quan.** `TransitionAsync` và `Approval_failure_rolls_back_all_line_reservations_and_unauthorized_requests_are_rejected`. [OrderService](../../backend/src/MiniErp.Infrastructure/Orders/OrderService.cs) · [OrderTests](../../backend/tests/MiniErp.IntegrationTests/OrderTests.cs)
- **Câu hỏi tiếp.** Tín dụng cần được đọc dưới khóa nào?
- **Lỗi thường gặp.** Commit từng mặt hàng.
- **Đánh đổi.** Trả lỗi nhất quán, nhưng đơn nhiều dòng giữ khóa lâu hơn.

### 13. Bắt đầu transaction đã đủ để chống bán vượt tồn chưa?

- **Trả lời ngắn.** Cần bảo vệ cả các bản ghi mà quyết định giữ hàng dựa vào.
- **Giải thích.** MiniErp khóa vị trí kho bằng `UPDLOCK,HOLDLOCK` khi đọc để giữ hàng. Miền kiểm tra số khả dụng. Rowversion và ràng buộc SQL bảo vệ cập nhật sai phiên bản hoặc số dư sai miền.
- **Ví dụ.** Hai đơn cùng cần 8 trong khi kho có 10. Ca cạnh tranh nhận một duyệt thành công và giữ tổng 8.
- **Mã liên quan.** `BalanceAsync` và test cạnh tranh duyệt. [OrderService](../../backend/src/MiniErp.Infrastructure/Orders/OrderService.cs) · [OrderTests](../../backend/tests/MiniErp.IntegrationTests/OrderTests.cs)
- **Câu hỏi tiếp.** Thứ tự khóa cố định giảm tình huống nào?
- **Lỗi thường gặp.** Đọc số khả dụng trước khi mở giao dịch.
- **Đánh đổi.** Giảm cạnh tranh sai, nhưng những lệnh chạm cùng vị trí có thể phải chờ.

### 14. Fulfillment xử lý một lần retry đúng cách thế nào?

- **Trả lời ngắn.** Gắn request ID ổn định với thao tác và kiểm tra nội dung khi phát lại.
- **Giải thích.** Chỉ mục duy nhất bảo vệ định danh. `FulfillAsync` tìm thao tác đã lưu và đối chiếu đơn, loại, dòng, quy cách và lô liên quan trước khi trả lại chi tiết.
- **Ví dụ.** Sau khi nhận 4 đơn vị, gửi lại cùng request trả trạng thái đã ghi mà không cộng thêm tồn.
- **Mã liên quan.** `FulfillAsync` và chỉ mục `OrderFulfillment.RequestId`. [OrderService](../../backend/src/MiniErp.Infrastructure/Orders/OrderService.cs) · [OrderModel](../../backend/src/MiniErp.Infrastructure/Orders/OrderModel.cs)
- **Câu hỏi tiếp.** Client giữ request ID qua mất mạng thế nào?
- **Lỗi thường gặp.** Sinh GUID mới mỗi lần bấm gửi lại.
- **Đánh đổi.** Cần lưu danh tính thao tác để tránh tác động nghiệp vụ lặp.

### 15. Hai yêu cầu giống nhau đến đồng thời thì sao?

- **Trả lời ngắn.** Khóa và ràng buộc cơ sở dữ liệu quyết định cách từng endpoint xử lý.
- **Giải thích.** Tạo đơn khóa theo request ID trước khi đọc yêu cầu cũ. Chuyển báo giá khóa nguồn và liên kết đơn bằng chỉ mục duy nhất. Các lệnh khác có thể trả xung đột khi tranh chấp.
- **Ví dụ.** Hai lần chuyển cùng báo giá đã chấp nhận trả cùng ID của một đơn nháp khi cả hai gặp nguồn đã được xử lý.
- **Mã liên quan.** `QuotationService.ConvertAsync` và ca retry/cạnh tranh. [QuotationService](../../backend/src/MiniErp.Infrastructure/Orders/QuotationService.cs) · [QuotationTests](../../backend/tests/MiniErp.IntegrationTests/QuotationTests.cs)
- **Câu hỏi tiếp.** Khi timeout khóa chờ, client nên kiểm tra kết quả đã lưu bằng cách nào?
- **Lỗi thường gặp.** Xem mọi 409 như lỗi có thể gửi mới.
- **Đánh đổi.** Chờ khóa hoặc xử lý xung đột để bảo vệ một kết quả.

### 16. Đối chiếu payload khi retry cần lưu ý gì?

- **Trả lời ngắn.** Một request ID phải đại diện cho cùng ý định nghiệp vụ.
- **Giải thích.** Tạo đơn dùng biểu diễn chuẩn hóa có thứ tự dòng ổn định. `DocumentFingerprint` chuẩn hóa cách biểu diễn số thập phân trước khi băm. Bản sửa nháp giữ dấu vân tay ban đầu.
- **Ví dụ.** Yêu cầu gốc được phát lại sau khi nháp đã sửa. Gửi cùng ID nhưng đổi số lượng sẽ xung đột.
- **Mã liên quan.** `DocumentFingerprint.Compute`, `OrderService.Fingerprint`. [DocumentFingerprint](../../backend/src/MiniErp.Application/DocumentFingerprint.cs) · [OrderService](../../backend/src/MiniErp.Infrastructure/Orders/OrderService.cs)
- **Câu hỏi tiếp.** Trường precondition nào có thể thay đổi mà ý định vẫn giữ nguyên?
- **Lỗi thường gặp.** Băm chuỗi JSON nguyên văn và coi thứ tự thuộc tính là nghiệp vụ.
- **Đánh đổi.** Cần duy trì quy tắc chuẩn hóa tương thích khi mở rộng hợp đồng.

### 17. IFinancePosting minh họa Dependency Inversion thế nào?

- **Trả lời ngắn.** Service ghi nhận đơn hàng dựa vào hợp đồng tài chính nhỏ.
- **Giải thích.** `IFinancePosting.AddInvoiceAsync` nhận nguồn đã định kiểu. `FinanceService` kiểm tra nguồn kho và đưa hóa đơn vào context. Luồng gọi kiểm soát thời điểm lưu và commit.
- **Ví dụ.** Nhận một phần đơn mua tạo hóa đơn phải trả cùng giao dịch với bút toán hàng nhập.
- **Mã liên quan.** Hợp đồng `IFinancePosting` và phần thực thi. [FinanceContracts](../../backend/src/MiniErp.Application/Finance/FinanceContracts.cs) · [FinanceService](../../backend/src/MiniErp.Infrastructure/Finance/FinanceService.cs)
- **Câu hỏi tiếp.** Nếu hóa đơn chuyển sang dịch vụ ngoài SQL, giao dịch hiện tại còn bảo đảm gì?
- **Lỗi thường gặp.** Service con tự commit riêng.
- **Đánh đổi.** Ranh giới phụ thuộc rõ hơn, nhưng chia sẻ context vẫn là yêu cầu tích hợp.

### 18. Vì sao một giao dịch có nhiều SaveChangesAsync?

- **Trả lời ngắn.** Các bước sau cần khóa chính hoặc trạng thái mà SQL vừa lưu.
- **Giải thích.** Một `SaveChangesAsync` trong giao dịch hiện tại gửi thay đổi vào SQL. Luồng nghiệp vụ còn có thể rollback toàn bộ nếu bước kế tiếp lỗi.
- **Ví dụ.** `FulfillAsync` lưu phiếu kho để lấy ID, lưu phân bổ lô, rồi ghi sổ và gắn nguồn hóa đơn vào đúng phiếu.
- **Mã liên quan.** Các lần lưu trong `FulfillAsync` và `StockService.PostAsync`. [OrderService](../../backend/src/MiniErp.Infrastructure/Orders/OrderService.cs) · [StockService](../../backend/src/MiniErp.Infrastructure/Inventory/StockService.cs)
- **Câu hỏi tiếp.** Làm sao kiểm tra lỗi sau lần SaveChanges đầu vẫn hoàn tác cả số dư?
- **Lỗi thường gặp.** Coi mỗi lần lưu là một commit độc lập.
- **Đánh đổi.** Nhiều lượt SQL để tạo liên kết đúng nguồn.

### 19. await using hỗ trợ rollback và dọn trạng thái ra sao?

- **Trả lời ngắn.** Khi rời scope, mã gọi chờ giải phóng giao dịch chưa hoàn tất.
- **Giải thích.** `DocumentTransaction.DisposeAsync` dispose giao dịch rồi xóa tracker trong `finally`. EF có thể đã đánh dấu một lần lưu thành công dù thao tác lớn bị rollback sau đó.
- **Ví dụ.** Test sửa đơn thất bại rồi thử lại trong cùng scope. Lần sau tải phiên bản còn trong SQL.
- **Mã liên quan.** `DocumentTransaction.DisposeAsync` và test sửa lại. [DocumentTransaction](../../backend/src/MiniErp.Infrastructure/Persistence/DocumentTransaction.cs) · [OrderTests](../../backend/tests/MiniErp.IntegrationTests/OrderTests.cs)
- **Câu hỏi tiếp.** Trạng thái tracker nào dễ gây lỗi khi thử lại?
- **Lỗi thường gặp.** Giữ entity đã theo dõi sau khi transaction rollback.
- **Đánh đổi.** Dọn trạng thái an toàn, lần sau phải đọc lại.

### 20. CancellationToken giúp gì khi người dùng rời màn hình?

- **Trả lời ngắn.** Nó cho phép ngừng công việc I/O còn chờ khi caller hủy.
- **Giải thích.** API truyền token xuống EF, truy vấn báo cáo Dapper và đọc stream. Một thao tác đã commit còn tồn tại. Trợ lý có hạn chờ provider và thao tác dừng riêng được lưu trong SQL.
- **Ví dụ.** Đọc workbook chuyển token tới `ReadAsync`. Bấm dừng trợ lý cập nhật trạng thái để phản hồi muộn không ghi đè.
- **Mã liên quan.** `ImportAsync` và `AssistantService.StopAsync`. [ProductWorkbook](../../backend/src/MiniErp.Infrastructure/Reporting/ProductWorkbook.cs) · [AssistantService](../../backend/src/MiniErp.Infrastructure/Assistant/AssistantService.cs)
- **Câu hỏi tiếp.** Sau mất phản hồi, client xác nhận thao tác đã commit thế nào?
- **Lỗi thường gặp.** Suy ra hủy request luôn hủy ghi.
- **Đánh đổi.** Giảm công việc thừa, nhưng cần hợp đồng khôi phục kết quả.

### 21. Vì sao ErpDbContext có vòng đời scoped?

- **Trả lời ngắn.** Context theo scope giữ một đơn vị công việc và tracker dùng chung trong request.
- **Giải thích.** `AddDbContext` dùng scoped mặc định. Các service trong cùng scope có thể phối hợp trên một context. Scope khác có kết nối và tracker của mình.
- **Ví dụ.** `OrderService` và `FinanceService` cùng bổ sung thay đổi của một lần giao hàng. `IFinancePosting` lấy từ đăng ký FinanceService scoped.
- **Mã liên quan.** Các đăng ký DI và context. [Program](../../backend/src/MiniErp.Api/Program.cs) · [ErpDbContext](../../backend/src/MiniErp.Infrastructure/Persistence/ErpDbContext.cs)
- **Câu hỏi tiếp.** Tạo scope thế nào cho một công việc nền?
- **Lỗi thường gặp.** Giữ context trong singleton.
- **Đánh đổi.** Chia sẻ trạng thái trong giao dịch, cần tránh giữ scope quá lâu.

### 22. Có thể Task.WhenAll trên hai truy vấn dùng cùng DbContext không?

- **Trả lời ngắn.** Chờ xong từng thao tác trên cùng một context.
- **Giải thích.** EF Core không hỗ trợ nhiều thao tác đang chạy trên một context. Context riêng cho phép chạy song song nhưng có tracker và phạm vi giao dịch riêng.
- **Ví dụ.** `DetailAsync` tải đơn, rồi đọc các lần thực hiện tuần tự để ghép phản hồi. Test cạnh tranh dùng các HTTP request độc lập.
- **Mã liên quan.** `OrderService.DetailAsync` và test sửa đồng thời. [OrderService](../../backend/src/MiniErp.Infrastructure/Orders/OrderService.cs) · [OrderTests](../../backend/tests/MiniErp.IntegrationTests/OrderTests.cs)
- **Câu hỏi tiếp.** Hai context đọc song song giữ cùng một ảnh dữ liệu bằng cách nào?
- **Lỗi thường gặp.** Khởi động cả hai task trước khi await task đầu.
- **Đánh đổi.** Đọc tuần tự dễ phối hợp, song có thể thêm thời gian chờ.

### 23. AsNoTracking hữu ích khi nào?

- **Trả lời ngắn.** Dùng cho truy vấn entity chỉ để đọc và chiếu ra phản hồi.
- **Giải thích.** Theo dõi thay đổi sử dụng bộ nhớ và phục vụ SaveChanges. Projection chỉ chứa scalar thường không gắn entity vào tracker. Luồng sửa cần entity tracked hoặc lệnh cập nhật rõ ràng.
- **Ví dụ.** `OrderService.DetailAsync` tải đơn với `AsNoTracking`, lấy dữ liệu dòng và đối tác để xây DTO.
- **Mã liên quan.** `OrderService.DetailAsync` và projection danh mục. [OrderService](../../backend/src/MiniErp.Infrastructure/Orders/OrderService.cs) · [CatalogService](../../backend/src/MiniErp.Infrastructure/Catalog/CatalogService.cs)
- **Câu hỏi tiếp.** Projection chứa entity bên trong có thể bị theo dõi không?
- **Lỗi thường gặp.** Sửa entity no-tracking rồi gọi SaveChanges.
- **Đánh đổi.** Đọc nhẹ hơn, cần đường ghi riêng.

### 24. MiniErp tránh truy vấn N+1 bằng cách nào?

- **Trả lời ngắn.** Chiếu dữ liệu cần thiết trong SQL hoặc nạp quan hệ có chủ đích.
- **Giải thích.** Kết hợp lọc, sắp xếp và phân trang trước khi lấy kết quả. Truy vấn chi tiết dùng Include với các quan hệ đã biết. Mỗi phương án cần xem SQL tạo ra và khối lượng dòng.
- **Ví dụ.** `ProductChoicesAsync` lọc và chiếu `ProductChoice` trong truy vấn. API không truy vấn tên đơn vị một lần cho mỗi SKU.
- **Mã liên quan.** `ProductChoicesAsync`, `OrderService.DetailAsync`. [CatalogService](../../backend/src/MiniErp.Infrastructure/Catalog/CatalogService.cs) · [OrderService](../../backend/src/MiniErp.Infrastructure/Orders/OrderService.cs)
- **Câu hỏi tiếp.** Include nhiều collection có thể sinh tích Descartes khi nào?
- **Lỗi thường gặp.** Gọi cơ sở dữ liệu trong vòng lặp các dòng báo cáo.
- **Đánh đổi.** Ít lượt SQL hơn, đổi lại cần kiểm soát độ rộng kết quả.

### 25. Vì sao kết hợp Dapper với EF Core?

- **Trả lời ngắn.** Dùng SQL có tham số cho phép tổng hợp báo cáo. EF đảm nhiệm ghi qua entity và migration.
- **Giải thích.** Báo cáo cần gom sự kiện theo mốc thời gian và đối soát nhiều nguồn. SQL diễn đạt trực tiếp các phép này. Dapper ánh xạ kết quả thành DTO.
- **Ví dụ.** `FinanceReport.AgingAsync` lấy hóa đơn và thanh toán đến cutoff, sau đó áp quy tắc bù trừ cho tuổi nợ.
- **Mã liên quan.** `FinanceReport.AgingAsync` và cấu hình entity. [FinanceReport](../../backend/src/MiniErp.Infrastructure/Finance/FinanceReport.cs) · [ErpDbContext](../../backend/src/MiniErp.Infrastructure/Persistence/ErpDbContext.cs)
- **Câu hỏi tiếp.** Vì sao cutoff chính xác phải bind dạng `datetime2(7)`?
- **Lỗi thường gặp.** Ghép dữ liệu lọc vào chuỗi SQL.
- **Đánh đổi.** Kiểm soát truy vấn tốt, nhưng phải duy trì mapping và kiểm thử SQL.

### 26. Vì sao bật quản lý lô cần khóa chung với luồng lập chứng từ?

- **Trả lời ngắn.** Dùng khóa ứng dụng chung để tránh có giao dịch chen vào giữa lúc kiểm tra điều kiện và bật theo dõi lô.
- **Giải thích.** Luồng ghi chứng từ lấy khóa chia sẻ trước các khóa nghiệp vụ. Luồng bật lô lấy khóa độc quyền trên cùng tài nguyên rồi mới kiểm tra tồn, lượng giữ và chứng từ mở. Khóa thuộc transaction nên SQL Server giải phóng khi transaction kết thúc.
- **Ví dụ.** Một người bật lô cho SKU tồn bằng 0 trong khi người khác lưu đơn mua mới. Quyết định phải phản ánh giao dịch nào hoàn thành trước. [Kiểm thử lô](../../backend/tests/MiniErp.IntegrationTests/LotTests.cs)
- **Mã liên quan.** `LockLotTrackingAsync` và `EnableAsync`. [DocumentTransaction](../../backend/src/MiniErp.Infrastructure/Persistence/DocumentTransaction.cs) · [LotService](../../backend/src/MiniErp.Infrastructure/Inventory/LotService.cs)
- **Câu hỏi tiếp.** Vì sao nhất quán thứ tự lấy khóa quan trọng khi có khóa sản phẩm và khóa vị trí kho?
- **Lỗi thường gặp.** Chạy kiểm tra tồn trước transaction và dùng kết quả đó để bật lô.
- **Đánh đổi.** Khóa độc quyền ngắn sẽ chặn thao tác ghi chứng từ trong lúc chuyển chế độ.

### 27. Ứng dụng xử lý deadlock và hết thời gian chờ SQL ra sao?

- **Trả lời ngắn.** Xung đột transaction trả HTTP 409 với mã nghiệp vụ để client đọc lại dữ liệu và quyết định bước tiếp theo.
- **Giải thích.** `ApiErrors` nhận diện lỗi SQL 1205, timeout `-2` và lỗi không lấy được khóa ứng dụng 51001, kể cả khi lỗi nằm trong exception lồng nhau. Các truy vấn đọc tài chính có retry hữu hạn cho deadlock, còn ghi cần xét transaction và khóa idempotency.
- **Ví dụ.** Một truy vấn đọc hóa đơn có thể chạy lại sau khi SQL chọn nó làm nạn nhân deadlock. Nếu POST ghi sổ mất phản hồi, client kiểm tra hoặc gửi lại đúng yêu cầu với cùng khóa. [Báo cáo kiểm thử](../TEST_REPORT.md)
- **Mã liên quan.** `SqlConflict` và `ReadWithRetryAsync`. [ApiErrors](../../backend/src/MiniErp.Api/ApiErrors.cs) · [FinanceService](../../backend/src/MiniErp.Infrastructure/Finance/FinanceService.cs)
- **Câu hỏi tiếp.** Client phân biệt `stale_version` với `transaction_conflict` thế nào?
- **Lỗi thường gặp.** Tự động gửi lại lệnh ghi bằng một UUID mới sau timeout.
- **Đánh đổi.** Chờ khóa có giới hạn giữ hệ thống phản hồi được, nhưng người dùng có thể phải tải lại chứng từ.

### 28. Kiểm kê theo lô xử lý thế nào khi tổng SKU giữ nguyên nhưng cơ cấu lô đổi?

- **Trả lời ngắn.** Đổi cơ cấu lô vẫn là biến động và có thể làm bản kiểm kê khác hết hiệu lực.
- **Giải thích.** Kiểm kê ghi số đếm thực tế của từng lô còn tồn, kể cả số 0. Tổng số đếm phải khớp dòng SKU theo đơn vị cơ sở. Mỗi lô ghi phần chênh lệch riêng và cập nhật phiên bản tồn tổng ngay cả khi chênh lệch cộng lại bằng 0.
- **Ví dụ.** Lô A giảm hai, lô B tăng hai. Phiếu kiểm kê đã chụp số dư trước thay đổi phải đếm lại dù tổng hàng còn nguyên. [Kiểm thử kiểm kê lô](../../backend/tests/MiniErp.IntegrationTests/LotTests.cs)
- **Mã liên quan.** Luồng ghi sổ kiểm kê và dịch vụ lô. [StockService](../../backend/src/MiniErp.Infrastructure/Inventory/StockService.cs) · [LotService](../../backend/src/MiniErp.Infrastructure/Inventory/LotService.cs)
- **Câu hỏi tiếp.** Lô đã hết tồn từ trước có cần xuất hiện trong lần đếm mới không?
- **Lỗi thường gặp.** Bỏ qua kiểm kê ngay khi tổng chênh lệch bằng 0.
- **Đánh đổi.** Kiểm tra phiên bản bảo vệ kết quả, nhưng đếm trong kho đang hoạt động có thể phải làm lại.

### 29. Đối soát giữ hàng cần kiểm tra gì ngoài tổng theo kho và SKU?

- **Trả lời ngắn.** Kiểm tra từng dòng đơn bán và đối chiếu tổng các dòng với lượng giữ trên vị trí tồn kho.
- **Giải thích.** Chỉ đơn bán còn cam kết giao mới có lượng giữ tương ứng. Một dòng giữ thiếu và một dòng giữ thừa có thể triệt tiêu khi cộng. Báo cáo chẩn đoán hiển thị lệch theo dòng và liên kết đến đơn để truy nguyên.
- **Ví dụ.** Hai đơn cùng SKU đang giữ 2 và 4, trong khi mỗi đơn phải giữ 3. Tổng vẫn là 6 dù cả hai dòng đều sai. [Kiểm thử đối soát](../../backend/tests/MiniErp.IntegrationTests/StockReconciliationTests.cs)
- **Mã liên quan.** Báo cáo đối soát hiện tại và bảng chẩn đoán React. [OperationsReport](../../backend/src/MiniErp.Infrastructure/Reporting/OperationsReport.cs) · [StockReconciliation](../../frontend/src/features/reports/stock-reconciliation.tsx)
- **Câu hỏi tiếp.** Vì sao đơn đã hủy một phần vẫn lưu lượng đã giao?
- **Lỗi thường gặp.** Dùng riêng phép so sánh tổng `Reserved` để kết luận dữ liệu đúng.
- **Đánh đổi.** Đọc chi tiết giúp tìm chính xác dòng sai, với thêm truy vấn và dữ liệu hiển thị theo quyền.

### 30. Khi giao hàng từng phần, dư nợ và cam kết chưa lập hóa đơn thay đổi thế nào?

- **Trả lời ngắn.** Phần đã giao chuyển sang phải thu, còn hàng chưa giao tiếp tục tính vào cam kết của đơn đã duyệt.
- **Giải thích.** Hạn mức so với tổng dư nợ dương theo đơn và phần đã duyệt chưa lập hóa đơn. Thu tiền giảm dư nợ theo phân bổ. Hủy phần còn lại giảm cam kết. Khi duyệt, hệ thống khóa cùng đối tác với luồng cập nhật hạn mức và thanh toán rồi tính lại.
- **Ví dụ.** Đơn 300 đã giao trị giá 100, chưa thu tiền. Phép tính gồm 100 phải thu và 200 cam kết, giả sử khách chưa có khoản khác. [Kiểm thử hạn mức](../../backend/tests/MiniErp.IntegrationTests/OrderCreditTests.cs)
- **Mã liên quan.** `CustomerCredit.CalculateAsync` và luồng duyệt `TransitionAsync`. [CreditExposure](../../backend/src/MiniErp.Infrastructure/Orders/CreditExposure.cs) · [OrderService](../../backend/src/MiniErp.Infrastructure/Orders/OrderService.cs)
- **Câu hỏi tiếp.** Hai đơn cùng khách, khác SKU có thể vượt hạn mức khi cùng duyệt bằng cách nào?
- **Lỗi thường gặp.** Cộng cả giá trị đơn đã duyệt vào dư nợ hiện tại sau khi giao một phần.
- **Đánh đổi.** Khóa theo khách bảo vệ hạn mức chung và tăng chờ ở khách có nhiều giao dịch đồng thời.

### 31. Hệ thống sửa sai một phiếu thu hoặc chi đã ghi sổ ra sao?

- **Trả lời ngắn.** Ghi bản đảo liên kết phiếu gốc và giữ nguyên phiếu gốc cùng các phân bổ lịch sử.
- **Giải thích.** Quyền đảo được kiểm tra tại API. `ReversePaymentAsync` đối chiếu khóa yêu cầu, lý do, người thực hiện, thứ tự thời gian và phụ thuộc hoàn tiền. Báo cáo đọc sự kiện đảo để điều chỉnh số dư kể từ ngày ghi đảo. Cùng yêu cầu hợp lệ chỉ tạo một lần đảo.
- **Ví dụ.** Khi đã hoàn tiền dựa trên phiếu thu, cần xử lý lần hoàn phụ thuộc trước khi đảo khoản thu gốc. Hai yêu cầu đồng thời cũng phải tôn trọng số tiền còn được hoàn. [Kiểm thử sửa sai thu chi](../../backend/tests/MiniErp.IntegrationTests/PaymentCorrectionTests.cs)
- **Mã liên quan.** `ReversePaymentAsync` và các kiểu sự kiện tài chính. [FinanceService](../../backend/src/MiniErp.Infrastructure/Finance/FinanceService.cs) · [FinanceRecords](../../backend/src/MiniErp.Domain/Finance/FinanceRecords.cs)
- **Câu hỏi tiếp.** Số dư tại ngày trước khi đảo sẽ hiển thị ra sao?
- **Lỗi thường gặp.** Xóa phân bổ để đưa hóa đơn về chưa thanh toán.
- **Đánh đổi.** Lưu sự kiện đầy đủ làm truy vấn nhiều bước hơn nhưng cho phép đối chiếu từng mốc.

### 32. MiniErp xoay vòng phiên đăng nhập thế nào khi hai tab cùng nhận HTTP 401?

- **Trả lời ngắn.** JWT ngắn hạn giữ trong bộ nhớ. Cookie refresh xoay vòng qua API và các tab tuần tự hóa yêu cầu cookie khi có Web Locks.
- **Giải thích.** Backend chỉ lưu hash refresh token và thay bằng hash mới khi làm mới phiên thành công. Trong một tab, `pendingRefresh` gộp các lần làm mới đồng thời. Web Locks điều phối giữa các tab cùng origin. API vẫn kiểm tra phiên còn hiệu lực và chính sách module trên mỗi thao tác cần quyền.
- **Ví dụ.** Hai tab có form đang sửa cùng làm mới phiên, nhận cookie mới theo thứ tự và giữ dữ liệu đã nhập. [Kiểm thử phiên nhiều tab](../../frontend/e2e/technical-hardening.spec.ts)
- **Mã liên quan.** `IdentityService.RefreshAsync`, `AuthEndpoints` và `refreshSession`. [IdentityService](../../backend/src/MiniErp.Infrastructure/Auth/IdentityService.cs) · [AuthEndpoints](../../backend/src/MiniErp.Api/Auth/AuthEndpoints.cs) · [API client](../../frontend/src/lib/api.ts)
- **Câu hỏi tiếp.** Phiên bị thu hồi trước khi JWT hết hạn thì request tiếp theo sẽ gặp điều gì?
- **Lỗi thường gặp.** Lưu refresh token thô trong `localStorage` hoặc cho phép cùng token xoay vòng hai lần.
- **Đánh đổi.** Mỗi lần kiểm tra phiên có chi phí đọc dữ liệu, đổi lại quyền truy cập bị thu hồi sớm hơn.

### 33. Nhật ký cấu trúc ghi gì, và vì sao vẫn cần lọc lại khi đọc?

- **Trả lời ngắn.** Lưu người thao tác, thời gian, trường đổi và giá trị trước/sau. Đọc audit vẫn phải kiểm tra quyền xem từng loại dữ liệu.
- **Giải thích.** `AuditEntry.Change` dựa vào JSON đầu vào được kiểm soát để nhận diện trường đã đổi, gắn ngữ cảnh request và lưu cùng giao dịch nghiệp vụ. Khi trả audit, server chiếu dữ liệu theo quyền hiện hành và chỉ đưa liên kết nguồn được phép.
- **Ví dụ.** Người có quyền đọc nhật ký có thể thấy lịch sử chỉnh sản phẩm, nhưng giá mua bị che nếu họ thiếu quyền tài chính tương ứng. [Kiểm thử audit](../../backend/tests/MiniErp.IntegrationTests/TechnicalHardeningTests.cs)
- **Mã liên quan.** `AuditEntry.Change` và `OperationsReport.AuditAsync`. [AuditEntry](../../backend/src/MiniErp.Infrastructure/Persistence/AuditEntry.cs) · [OperationsReport](../../backend/src/MiniErp.Infrastructure/Reporting/OperationsReport.cs)
- **Câu hỏi tiếp.** Khác biệt giữa trường correlation ID và trường xác định đối tượng đang được sửa là gì?
- **Lỗi thường gặp.** Ghi nguyên request chứa thông tin xác thực hoặc trả toàn bộ JSON vì người dùng có quyền audit.
- **Đánh đổi.** Snapshot dễ đọc thêm chi phí lưu trữ và phải duy trì quy tắc che dữ liệu khi mở rộng trường.

### 34. Bộ phân giải bảng giá chọn mức giá nào khi nhiều bảng cùng khớp?

- **Trả lời ngắn.** Xét phạm vi khách hàng, nhóm khách và bảng chung theo thứ tự ưu tiên đã định, sau đó áp dụng các khóa sắp xếp cố định.
- **Giải thích.** Bảng còn hiệu lực và bậc đạt ngưỡng số lượng mới vào tập ứng viên. SQL xét độ riêng của phạm vi, `Priority`, mức tối thiểu phù hợp, ngày hiệu lực rồi mã và ID. Từng bậc phải khớp đơn vị và hệ số hiện hành. Khi thiếu ứng viên, lấy giá danh mục theo quy cách.
- **Ví dụ.** Bảng khách riêng có thể thắng một bảng chung có `Priority` cao hơn. [Kiểm thử bộ phân giải](../../backend/tests/MiniErp.IntegrationTests/PricingTests.cs)
- **Mã liên quan.** `PricingService.ResolveAsync`, đặc biệt `OUTER APPLY` và thứ tự chọn `TOP (1)`. [PricingService](../../backend/src/MiniErp.Infrastructure/Orders/PricingService.cs)
- **Câu hỏi tiếp.** Mức giá cũ có còn hợp lệ khi hệ số của một thùng thay đổi?
- **Lỗi thường gặp.** Chọn mức rẻ nhất hoặc trộn bậc tính theo cái và thùng.
- **Đánh đổi.** Thứ tự cố định giúp giải thích và lặp lại kết quả, nhưng mọi tích hợp phải dùng chung quy tắc đó.

### 35. Làm thế nào để một báo giá tạo đúng một đơn bán dù có hai yêu cầu chuyển cùng lúc?

- **Trả lời ngắn.** Khóa báo giá, tra đơn nguồn, tạo đơn nháp và ghi liên kết trong cùng transaction.
- **Giải thích.** `ConvertAsync` trả đơn đã gắn với `SourceQuotationId` nếu có. Lần đầu kiểm tra trạng thái và `rowversion`, kiểm tra đơn vị cơ sở, rồi sao chép giá và chiết khấu đã chốt. Ràng buộc duy nhất trên liên kết nguồn chặn hai đơn cùng trỏ một báo giá.
- **Ví dụ.** Hai lần bấm chuyển cùng một báo giá đã chấp nhận phải nhận cùng số đơn. Nếu phát sinh lỗi trước commit, cả đơn nháp và thay đổi trạng thái cùng rollback. [Kiểm thử chuyển báo giá](../../backend/tests/MiniErp.IntegrationTests/QuotationTests.cs)
- **Mã liên quan.** `ConvertAsync` và ánh xạ `SourceQuotationId`. [QuotationService](../../backend/src/MiniErp.Infrastructure/Orders/QuotationService.cs) · [OrderModel](../../backend/src/MiniErp.Infrastructure/Orders/OrderModel.cs)
- **Câu hỏi tiếp.** Vì sao đơn nháp tạo từ báo giá vẫn đi qua duyệt tín dụng?
- **Lỗi thường gặp.** Chạy lại tra giá danh mục trong lúc chuyển báo giá.
- **Đánh đổi.** Giá và chiết khấu cần thêm snapshot để giữ nội dung đã thỏa thuận qua các bước sau.

### 36. Vì sao dòng chứng từ lưu cả lượng nhập và lượng theo đơn vị cơ sở?

- **Trả lời ngắn.** Lượng nhập giữ cách giao dịch đã thỏa thuận, còn lượng cơ sở dùng để tính tồn và thực hiện đơn.
- **Giải thích.** `UnitConversion` nhân lượng nhập với hệ số và kiểm tra miền giá trị. Dòng chứng từ lưu tên đơn vị, hệ số và lượng đã nhập. Quy cách trong danh mục có thể đổi sau đó, trong khi bút toán và cách hiển thị chứng từ cũ vẫn dùng hệ số đã lưu.
- **Ví dụ.** Đơn đã lưu một thùng bằng ba chai luôn ghi nhận ba chai dù danh mục đổi thành năm chai mỗi thùng. [Kiểm thử trình duyệt quy đổi](../../frontend/e2e/unit-conversion.spec.ts)
- **Mã liên quan.** `UnitConversion.BaseQuantity` và `UnitQuantity`. [ProductUnit](../../backend/src/MiniErp.Domain/Catalog/ProductUnit.cs) · [ProductUnitSelect](../../frontend/src/components/product-unit-select.tsx)
- **Câu hỏi tiếp.** Khi nào phép quy đổi sẽ bị từ chối vì độ chính xác vượt mức cho phép?
- **Lỗi thường gặp.** Dùng hệ số danh mục hiện tại để dựng lại số lượng trên phiếu cũ.
- **Đánh đổi.** Tốn thêm cột snapshot và phải xác thực đơn vị trước khi ghi dòng mới.

### 37. Vì sao barcode gắn với quy cách và hệ số đã chốt?

- **Trả lời ngắn.** Nhãn vật lý phải giữ cùng ý nghĩa từ lúc in đến lúc quét.
- **Giải thích.** Bản ghi barcode lưu sản phẩm, đơn vị cơ sở, đơn vị quét và hệ số. Tra cứu và lưu phiếu kiểm tra mã còn hoạt động và quy cách còn tương thích. Một nhãn cũ cần thay bằng mã mới khi quy cách thay đổi. Mỗi lần quét bàn phím hợp lệ tăng một đơn vị nhập trên dòng cùng quy cách.
- **Ví dụ.** Mã in cho thùng ba chai bị từ chối nếu danh mục đổi hệ số thành năm. Một yêu cầu đã thành công vẫn trả lại chứng từ cũ khi replay. [Kiểm thử barcode](../../backend/tests/MiniErp.IntegrationTests/BarcodeTests.cs)
- **Mã liên quan.** `BarcodeService` và `BarcodeScanner`. [Dịch vụ barcode](../../backend/src/MiniErp.Infrastructure/Catalog/BarcodeService.cs) · [Giao diện quét](../../frontend/src/components/barcode-scanner.tsx)
- **Câu hỏi tiếp.** Vì sao mã `00Ab` và `00AB` hoặc mã có số 0 ở đầu phải được lưu nguyên dạng?
- **Lỗi thường gặp.** Ép barcode sang kiểu số hoặc tự chuẩn hóa chữ hoa.
- **Đánh đổi.** Cần quản lý vòng đời và in nhãn mới khi quy cách đổi.

### 38. FEFO và giá vốn bình quân phối hợp thế nào khi xuất kho?

- **Trả lời ngắn.** FEFO chọn lô vật lý theo hạn dùng, còn sổ kho định giá theo bình quân của SKU tại kho xuất.
- **Giải thích.** Luồng ghi sổ chọn lô còn hạn hết sớm trước, ghi biến động và lượng tồn sau theo từng lô. Ngày hạn dùng vẫn hợp lệ đến hết ngày nghiệp vụ. Bút toán xuất chụp giá bình quân tại thời điểm ghi sổ và giá đó không đổi theo phần chia lô.
- **Ví dụ.** Xuất năm đơn vị khi lô sớm còn bốn và lô muộn còn hai. Phân bổ là bốn từ lô sớm, một từ lô muộn, cùng đơn giá vốn bình quân. [Kiểm thử FEFO trình duyệt](../../frontend/e2e/lots.spec.ts)
- **Mã liên quan.** Áp dụng lô và ghi bút toán kho. [LotService](../../backend/src/MiniErp.Infrastructure/Inventory/LotService.cs) · [StockService](../../backend/src/MiniErp.Infrastructure/Inventory/StockService.cs)
- **Câu hỏi tiếp.** Xử lý thế nào khi tổng tồn đủ nhưng lượng tồn còn hạn thiếu?
- **Lỗi thường gặp.** Lấy giá vốn riêng của lô đã chọn rồi dùng làm giá vốn thương mại.
- **Đánh đổi.** Cần theo dõi đồng thời tồn tổng và tồn lô, rồi đối chiếu giữa hai sổ.

### 39. Trả một lô theo đơn khác gì đảo chứng từ có lô?

- **Trả lời ngắn.** Trả hàng tạo giao dịch có số lượng riêng. Đảo chứng từ hoàn tác đúng bút toán nguồn trong điều kiện cho phép.
- **Giải thích.** Khi trả hàng, backend giới hạn mỗi lô theo lượng thực đã giao hoặc nhận của đơn, sau khi tính các lần trả và đảo. Khi đảo, hệ thống kiểm tra lịch sử vị trí tồn và ghi đối ứng trên đúng lô đã biến động. Lịch sử chưa có bằng chứng lô bị từ chối khi cần truy nguồn.
- **Ví dụ.** Đơn từng giao bốn đơn vị từ lô A và một đơn vị từ lô B. Yêu cầu trả hai đơn vị từ lô B bị từ chối dù lô B còn hàng trong kho. [Kiểm thử trả lô](../../backend/tests/MiniErp.IntegrationTests/LotTests.cs)
- **Mã liên quan.** Luồng thực hiện và đảo đơn cùng dịch vụ quản lý lô. [OrderService](../../backend/src/MiniErp.Infrastructure/Orders/OrderService.cs) · [LotService](../../backend/src/MiniErp.Infrastructure/Inventory/LotService.cs)
- **Câu hỏi tiếp.** Vì sao đảo trực tiếp phiếu kho gắn với đơn bị chặn?
- **Lỗi thường gặp.** Áp FEFO lần nữa để chọn lô cho lần đảo.
- **Đánh đổi.** Truy nguyên chính xác phụ thuộc lịch sử và có thể yêu cầu lập chứng từ điều chỉnh mới.

### 40. Hoạch định tránh trừ hàng giữ chỗ hai lần như thế nào?

- **Trả lời ngắn.** Bắt đầu từ tồn khả dụng, cộng hàng mua đủ điều kiện và chỉ trừ nhu cầu bán chưa được giữ.
- **Giải thích.** `Available` đã trừ toàn bộ `Reserved`. Nhu cầu giao trong kỳ được tách lượng đã giữ, lượng chưa giữ và nguồn đơn. Khi cần bổ sung, đề xuất xét tồn mục tiêu, lượng mua đã lên kế hoạch, lượng mua tối thiểu và bội số. Tạo đơn nháp kiểm tra lại phiên bản chính sách và lượng đề xuất.
- **Ví dụ.** Tồn 10, giữ 4, có đúng 4 đơn vị nhu cầu giao đã giữ và không có nhập sắp tới. Tồn dự kiến là 6. [Kiểm thử hoạch định](../../backend/tests/MiniErp.IntegrationTests/PlanningTests.cs)
- **Mã liên quan.** `PlanningService.ListAsync` và `CreateDraftsAsync`. [PlanningService](../../backend/src/MiniErp.Infrastructure/Inventory/PlanningService.cs)
- **Câu hỏi tiếp.** Khi nhà cung cấp chưa được chọn, đề xuất và nút tạo đơn nên thể hiện thế nào?
- **Lỗi thường gặp.** Trừ mọi nhu cầu giao khỏi tồn khả dụng một lần nữa.
- **Đánh đổi.** Tính lại lúc tạo nháp có thể từ chối lựa chọn đã cũ và yêu cầu người dùng xem lại.

### 41. BI phân biệt giá trị đơn, doanh thu và thực thu bằng cách nào?

- **Trả lời ngắn.** Mỗi chỉ số dùng nguồn giao dịch và thời điểm nghiệp vụ riêng.
- **Giải thích.** Giá trị đơn dựa trên dòng thuộc đơn lập trong kỳ. Doanh thu thuần lấy hóa đơn và các lần ghi giảm hoặc đảo theo ngày ghi nhận. Thực thu dựa trên phiếu thu, hoàn và đảo. Kỳ tính theo ngày Việt Nam với cận cuối loại trừ. Chỉ tiêu thiếu phân bổ chính xác hoặc thiếu quyền được để trống hoặc ẩn theo ngữ cảnh.
- **Ví dụ.** Đơn lập tháng trước, giao tháng này và thu tháng sau xuất hiện ở ba kỳ khác nhau theo ba chỉ số. [Kiểm thử BI bán hàng](../../backend/tests/MiniErp.IntegrationTests/SalesAnalysisTests.cs)
- **Mã liên quan.** `SalesAnalysis.RunAsync` và `SourcesAsync` trả chỉ số và chứng từ theo cùng phạm vi. [SalesAnalysis](../../backend/src/MiniErp.Infrastructure/Reporting/SalesAnalysis.cs)
- **Câu hỏi tiếp.** Có thể tính biên lợi nhuận từng SKU từ giá vốn hóa đơn cũ khi thiếu phân bổ không?
- **Lỗi thường gặp.** Dùng tổng tiền đơn để giải thích doanh thu đã ghi sổ.
- **Đánh đổi.** Người đọc cần định nghĩa và mốc dữ liệu bên cạnh chỉ số để so sánh đúng.

### 42. Làm thế nào để bảng BI, truy nguồn và tệp Excel dùng cùng phạm vi được phép?

- **Trả lời ngắn.** Cùng bộ lọc đã áp dụng, cùng quyền ở server, tách phân trang khỏi phạm vi xuất.
- **Giải thích.** `BiEndpoints` kiểm tra `Reports.View` và quyền từng phân hệ. Dịch vụ chiếu cột, nguồn và tiền theo quyền. Truy nguồn dùng thêm khóa nhóm. Excel bỏ phân trang màn hình, giới hạn 5.000 nhóm và báo thu hẹp lọc nếu vượt giới hạn. Giao diện chỉ xuất từ tham số đang áp dụng.
- **Ví dụ.** Thay khách hàng trong form rồi bấm Xuất Excel trước khi áp dụng vẫn xuất dữ liệu của khách đang thấy trên bảng. [Kiểm thử BI trình duyệt](../../frontend/e2e/bi.spec.ts)
- **Mã liên quan.** `MapBiReports`, `BiWorkbook.Create` và `ReportBody`. [BiEndpoints](../../backend/src/MiniErp.Api/Reporting/BiEndpoints.cs) · [BiWorkbook](../../backend/src/MiniErp.Infrastructure/Reporting/BiWorkbook.cs) · [BiPage](../../frontend/src/features/bi/bi.tsx)
- **Câu hỏi tiếp.** Vì sao cần kiểm tra quyền riêng ở cả URL nguồn và URL workbook?
- **Lỗi thường gặp.** Xuất mảng của trang hiện tại hoặc chỉ ẩn nút trong React.
- **Đánh đổi.** Giới hạn xuất bảo vệ tài nguyên và yêu cầu lọc chặt với báo cáo lớn.

### 43. TypeScript bảo vệ giao diện ở đâu và dữ liệu mạng cần kiểm tra ở đâu?

- **Trả lời ngắn.** TypeScript kiểm tra tương thích kiểu khi viết mã. API vẫn xác thực dữ liệu nhận được qua HTTP.
- **Giải thích.** `api<T>` giúp component đọc đúng cấu trúc DTO dự kiến, nhưng tham số kiểu bị xóa khi chạy. React dùng kiểu union cho chế độ và xử lý nhánh rõ ràng. Các bộ lọc và quyền có tác động nghiệp vụ vẫn được giới hạn lại ở endpoint hoặc service.
- **Ví dụ.** Composer trợ lý chỉ hiển thị chủ đề theo chế độ. Gửi một `intent` lạ trực tiếp qua API vẫn bị từ chối, dù trình duyệt bình thường không đưa lựa chọn đó. [Kiểm thử bằng chứng trợ lý](../../backend/tests/MiniErp.IntegrationTests/AssistantEvidenceTests.cs)
- **Mã liên quan.** `api<T>`, union `Mode`, và `AssistantEvidence.ValidateScope`. [API client](../../frontend/src/lib/api.ts) · [Contracts](../../frontend/src/features/assistant/contracts.ts) · [AssistantEvidence](../../backend/src/MiniErp.Infrastructure/Assistant/AssistantEvidence.cs)
- **Câu hỏi tiếp.** Trường `number | null` giúp giao diện báo cáo tránh hiểu nhầm gì?
- **Lỗi thường gặp.** Dùng ép kiểu TypeScript để thay kiểm tra dữ liệu không đáng tin.
- **Đánh đổi.** Đồng bộ kiểu giữa frontend và backend tốn công, nhưng làm thay đổi hợp đồng dễ phát hiện hơn.

### 44. Cache React Query tránh lộ dữ liệu giữa tài khoản và lần đổi quyền thế nào?

- **Trả lời ngắn.** Xóa cache khi đổi tài khoản và đưa quyền vào khóa truy vấn của các màn hình nhạy cảm.
- **Giải thích.** `publish` so sánh ID tài khoản, tăng phiên bản phiên và xóa cache khi chủ thể thay đổi. BI và trợ lý còn dùng khóa theo tập quyền, giúp phản hồi cũ không tái xuất hiện khi hồ sơ cùng người dùng đã đổi quyền. Backend kiểm tra lại quyền trước khi trả báo cáo hoặc lịch sử.
- **Ví dụ.** Đăng xuất quản trị viên rồi đăng nhập nhân viên mua hàng trong cùng trình duyệt. Truy cập hội thoại của người cũ trả 404 và không hiện câu hỏi hay dữ liệu. [Kiểm thử sở hữu hội thoại](../../frontend/e2e/assistant.spec.ts)
- **Mã liên quan.** `publish`, `ReportBody` và `scopeOf`. [API client](../../frontend/src/lib/api.ts) · [BI](../../frontend/src/features/bi/bi.tsx) · [Hợp đồng trợ lý](../../frontend/src/features/assistant/contracts.ts)
- **Câu hỏi tiếp.** Vì sao API trả cùng 404 cho đơn bị cấm xem và ID không tồn tại? [Kiểm thử ranh giới quyền](../../backend/tests/MiniErp.IntegrationTests/SecurityBoundaryTests.cs)
- **Lỗi thường gặp.** Dùng duy nhất tên endpoint làm cache key cho dữ liệu theo quyền.
- **Đánh đổi.** Xóa hoặc tách cache làm tăng lượt tải lại khi đổi ngữ cảnh.

### 45. Vì sao tải nền của React Query không được ghi đè bản nháp đang sửa?

- **Trả lời ngắn.** Khởi tạo form từ snapshot đã mở và chỉ thay snapshot khi người dùng xác nhận tải lại.
- **Giải thích.** Dữ liệu query phục vụ làm mới màn hình, còn form giữ giá trị nhập, trạng thái dirty và phiên bản đã tải. Khi lưu, frontend gửi `rowversion` của bản đó. Nếu server trả 409, cảnh báo cho phép xem xét và xác nhận bỏ thay đổi trước khi lấy bản mới.
- **Ví dụ.** Hai tab mở cùng đơn. Tab thứ nhất lưu, tab thứ hai gặp 409 và vẫn thấy ghi chú vừa nhập. Một bài kiểm tra khác mô phỏng GET nền lỗi rồi lưu phiếu kho với phiên bản ban đầu. [Kiểm thử luồng chứng từ](../../frontend/e2e/document-workflow.spec.ts)
- **Mã liên quan.** `OrderForm`, `StockForm` và `ConflictNotice`. [OrderForm](../../frontend/src/features/orders/order-form.tsx) · [StockForm](../../frontend/src/features/inventory/stock-form.tsx) · [DocumentWorkflow](../../frontend/src/components/document-workflow.tsx)
- **Câu hỏi tiếp.** Nếu PUT thành công nhưng mất phản hồi, cần kiểm tra gì trước khi bỏ bản local?
- **Lỗi thường gặp.** Gọi `reset` mỗi khi query trả về đối tượng khác.
- **Đánh đổi.** Giữ form độc lập đòi hỏi trạng thái đồng bộ và nút tải lại rõ ràng.

### 46. Chọn unit test, SQL integration test hay Playwright cho một lỗi mới như thế nào?

- **Trả lời ngắn.** Chọn tầng thấp nhất tái tạo được lỗi, bổ sung kiểm tra giao diện khi trải nghiệm người dùng là một phần của hành vi.
- **Giải thích.** Unit test kiểm tra bất biến và phép tính thuần. Integration test qua HTTP và SQL Server kiểm tra khóa, rollback, ràng buộc và phân quyền. Playwright kiểm tra giao diện vận hành, số liệu hiển thị, bàn phím và các trình duyệt.
- **Ví dụ.** Tính lượng cơ sở dùng unit test. Hai yêu cầu xuất tranh cùng lô cần SQL thật. Lọc hạn dùng rồi mở chứng từ nguồn từ bảng cần Playwright. [Quy đổi](../../backend/tests/MiniErp.UnitTests/UnitConversionTests.cs) · [Lô](../../backend/tests/MiniErp.IntegrationTests/LotTests.cs) · [Luồng trình duyệt](../../frontend/e2e/lots.spec.ts)
- **Mã liên quan.** Dự án test .NET, Playwright và báo cáo kết quả. [Cấu hình Playwright](../../frontend/playwright.config.ts) · [Báo cáo kiểm thử](../TEST_REPORT.md)
- **Câu hỏi tiếp.** Vì sao provider thật và provider giả cần được ghi nhận riêng trong báo cáo kiểm thử?
- **Lỗi thường gặp.** Dùng bộ nhớ thay SQL Server rồi tuyên bố đã kiểm tra deadlock và `rowversion`.
- **Đánh đổi.** Kiểm thử tích hợp và E2E sát thực tế hơn nhưng chậm và cần fixture cô lập.

### 47. Docker và CI tham gia xác minh cùng một bản ứng dụng ra sao?

- **Trả lời ngắn.** CI tạo SQL tạm, dùng gói đã khóa và chạy app đã build để kiểm chứng qua những điểm vào thông thường.
- **Giải thích.** Workflow khởi động SQL Server trong Docker, chờ truy vấn sẵn sàng, restore NuGet ở locked mode và cài npm từ lockfile. Pipeline build và chạy test backend, lint/typecheck/test/build frontend, migrate/seed môi trường cô lập rồi chạy Playwright với trình duyệt đã cài.
- **Ví dụ.** Bài kiểm tra lưu đơn chạy qua UI → HTTP → cơ sở dữ liệu CI. Khi lỗi, báo cáo và log làm rõ bước hỏng trước khi kiểm tra lại. [Workflow CI](../../.github/workflows/ci.yml)
- **Mã liên quan.** Job `verify` và định nghĩa ảnh triển khai. [CI](../../.github/workflows/ci.yml) · [Dockerfile API](../../Dockerfile.api) · [Dockerfile web](../../Dockerfile.web)
- **Câu hỏi tiếp.** Pipeline cần giữ lại artefact nào để phân biệt lỗi trình duyệt, API và SQL?
- **Lỗi thường gặp.** Cho test ghi vào database đang sử dụng hoặc bỏ qua lockfile.
- **Đánh đổi.** SQL và ba engine tăng thời lượng kiểm tra, đổi lại bắt được khác biệt môi trường mà unit test không thấy.

### 48. Vì sao tách quyền migrate khỏi runtime và diễn tập phục hồi trước khi triển khai?

- **Trả lời ngắn.** Runtime cần quyền nghiệp vụ. Tác vụ nâng schema dùng danh tính riêng và cần kế hoạch phục hồi được thử thực tế.
- **Giải thích.** Compose production chạy API và web riêng, Nginx nhận HTTPS. SQL runtime được cấp quyền theo schema, còn migration dùng cấu hình riêng. Diễn tập sao lưu, khôi phục vào database cô lập, chạy `CHECKDB` và đối chiếu fingerprint để kiểm chứng lịch sử còn nguyên.
- **Ví dụ.** Mốc G khôi phục schema 13 và nâng một bản sao schema 8 lên 13, kiểm tra dấu vết lịch sử và tính toàn vẹn. Xác minh TLS triển khai vẫn phụ thuộc môi trường Docker thực. [Nghiệm thu G](../V3_MILESTONE_G.md)
- **Mã liên quan.** Compose runtime/migration và cấp quyền SQL. [Production](../../compose.production.yaml) · [Migration](../../compose.migration.yaml) · [Provision](../../deploy/provision-runtime.sh)
- **Câu hỏi tiếp.** `RESTORE VERIFYONLY` khác việc khôi phục và chạy `CHECKDB` ở đâu?
- **Lỗi thường gặp.** Dùng tài khoản SQL có quyền DDL để phục vụ mọi request runtime.
- **Đánh đổi.** Thêm bước cấp quyền và diễn tập nhưng giảm phạm vi tác động của sự cố.

### 49. Trợ lý lấy bằng chứng kiểu gì, và khác RAG dùng vector ở đâu?

- **Trả lời ngắn.** MiniErp truy xuất tài liệu theo chủ đề hoặc từ khóa và gọi dịch vụ đọc theo hợp đồng để lấy số liệu nghiệp vụ.
- **Giải thích.** `AssistantEvidence` giới hạn chế độ, chủ đề, bộ lọc và quyền trước khi đọc báo cáo. Tài liệu nội bộ có ID và phiên bản cố định. Phần mô hình nhận bảng bằng chứng và tập trích dẫn đã chọn. React hiển thị bảng do backend tính và phần giải thích dạng text. MiniErp dùng truy xuất có giới hạn theo nhánh, chưa dùng embedding hay kho vector.
- **Ví dụ.** Câu hỏi doanh thu dùng cùng kỳ và bộ lọc với BI, còn trợ lý chỉ diễn giải số tổng đã tính. [Kiểm thử bằng chứng](../../backend/tests/MiniErp.IntegrationTests/AssistantEvidenceTests.cs)
- **Mã liên quan.** `AssistantEvidence.BuildAsync` và `AssistantTurn`. [AssistantEvidence](../../backend/src/MiniErp.Infrastructure/Assistant/AssistantEvidence.cs) · [AssistantTurn](../../frontend/src/features/assistant/assistant-turn.tsx)
- **Câu hỏi tiếp.** Hệ thống nên làm gì khi người dùng mất quyền xem một nguồn đã được trích trong lịch sử?
- **Lỗi thường gặp.** Giao cho mô hình tự viết SQL hoặc tự tính chỉ số từ dữ liệu thiếu phân bổ.
- **Đánh đổi.** Phạm vi câu hỏi hẹp hơn, đổi lại quyền và nguồn có thể kiểm chứng.

### 50. Hệ thống giới hạn và theo dõi một lượt gọi AI thế nào khi có timeout hoặc người dùng dừng?

- **Trả lời ngắn.** Giữ chỗ ngân sách trong SQL trước khi gửi, theo dõi trạng thái theo request ID và đối chiếu phản hồi với nguồn đã cấp.
- **Giải thích.** Các lượt trùng hash và UUID nhận lại trạng thái đã lưu. Lúc chờ HTTP, transaction đã được giải phóng. Stop lưu trạng thái để phản hồi đến trễ không ghi đè. Timeout hoặc kết quả chưa rõ giữ phần ngân sách đã đặt chỗ. Provider có giới hạn thời gian, kích thước và token, và chỉ chấp nhận ID nguồn hợp lệ.
- **Ví dụ.** UI mất phản hồi và kiểm tra lại bằng GET theo ID cũ. Chế độ mặc định chưa cấu hình vẫn mở tài liệu đã cấp quyền. Luồng provider thành công được kiểm bằng handler giả. [Kiểm thử trợ lý](../../backend/tests/MiniErp.IntegrationTests/AssistantTests.cs)
- **Mã liên quan.** `AskAsync`, `StopAsync` và `CompleteAsync`. [AssistantService](../../backend/src/MiniErp.Infrastructure/Assistant/AssistantService.cs) · [AssistantProvider](../../backend/src/MiniErp.Infrastructure/Assistant/AssistantProvider.cs)
- **Câu hỏi tiếp.** Tại sao phiên chưa rõ usage cần giữ ngân sách đã đặt chỗ?
- **Lỗi thường gặp.** Tự gửi lại câu hỏi với ID mới sau timeout hoặc trả liên kết do mô hình tự tạo.
- **Đánh đổi.** Giữ chỗ bảo thủ hạn chế chi phí ngoài dự kiến và có thể làm quota khả dụng thấp hơn tạm thời.
