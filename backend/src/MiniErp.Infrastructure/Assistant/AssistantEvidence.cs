using MiniErp.Application.Assistant;
using MiniErp.Application.Auth;
using MiniErp.Application.Reporting;
using MiniErp.Domain;
using MiniErp.Domain.Finance;
using MiniErp.Domain.Orders;
using MiniErp.Infrastructure.Finance;
using MiniErp.Infrastructure.Inventory;
using MiniErp.Infrastructure.Orders;
using MiniErp.Infrastructure.Reporting;

namespace MiniErp.Infrastructure.Assistant;

public sealed class AssistantEvidence(SalesAnalysis sales, PlanningService planning, OperationsReport operations,
    InventoryReport inventory, FinanceReport finance, OrderService orders, TimeProvider clock) : IAssistantEvidence
{
    private sealed record Guide(string Section, string Title, string Text, string[] Grants, string[] Terms);
    private const string Version = "V3-2026-11-28";
    private static readonly Guide[] Guides =
    [
        new("sales", "Bán hàng và giao từng phần",
            "Lập đơn bán nháp và kiểm tra khách hàng, kho, số lượng, giá đã thỏa thuận. Gửi duyệt, rồi người có quyền duyệt kiểm tra hạn mức công nợ. Khi được duyệt, số lượng được giữ chỗ. Kho giao từng phần trên đơn; mỗi lần ghi sổ đồng thời cập nhật tồn, đơn, giá vốn, hóa đơn nội bộ và nhật ký. Hủy phần còn lại giải phóng hàng chưa giao, giữ lịch sử đã phát sinh. Trả hàng không mở lại nhu cầu giao trên đơn cũ.",
            [Permissions.ViewSales], ["bán", "giao hàng", "đơn bán", "giữ chỗ"]),
        new("purchasing", "Mua hàng và nhận từng phần",
            "Nhân viên mua hàng lập đơn nháp với nhà cung cấp, kho và ngày dự kiến, rồi gửi duyệt. Kho nhận từng phần từ đơn đã duyệt; không được nhận vượt phần còn lại. Mỗi lần nhận ghi tồn và phải trả trong cùng giao dịch. Hàng trả phải thuộc lượng đã nhận chưa trả. Không tự gửi đơn hoặc liên hệ nhà cung cấp từ hệ thống.",
            [Permissions.ViewPurchasing], ["mua", "nhận hàng", "nhà cung cấp"]),
        new("inventory", "Nhập, xuất, chuyển và kiểm kê",
            "Phiếu nháp chưa tác động tồn. Ghi sổ mới cập nhật số dư và stock ledger. Xuất chỉ dùng tồn khả dụng: tồn thực tế trừ giữ chỗ. Chuyển kho mang giá vốn xuất sang kho đích. Kiểm kê nhập số đếm thực tế và kiểm tra phiên bản tồn đã chụp khi lập phiếu; tồn thay đổi thì phải đếm lại. Điều chỉnh và kiểm kê cần lý do. Chỉ đảo khi chứng từ vẫn là biến động mới nhất ở mọi vị trí bị ảnh hưởng.",
            [Permissions.ViewInventory], ["nhập kho", "xuất", "chuyển", "kiểm kê", "tồn khả dụng"]),
        new("approvals", "Duyệt và yêu cầu chỉnh sửa",
            "Đơn đi từ Nháp đến Chờ duyệt rồi Đã duyệt, Từ chối hoặc Yêu cầu sửa. Người lập, sửa gần nhất hoặc gửi duyệt không tự duyệt nếu thiếu quyền ngoại lệ. Đơn vượt ngưỡng phê duyệt cần quyền bổ sung. Duyệt đơn bán vượt hạn mức công nợ cần quyền riêng và lý do. Yêu cầu sửa phải ghi phần cần bổ sung; bản trả sửa phải thay đổi trước khi gửi lại. Từ chối là trạng thái kết thúc.",
            [Permissions.ViewSales], ["duyệt", "từ chối", "chỉnh sửa", "hạn mức"]),
        new("finance", "Công nợ, thu chi và sửa sai",
            "Hóa đơn nội bộ phát sinh từ giao hoặc nhận hàng, không phải từ việc lập đơn. Tiền thu chi phân bổ vào hóa đơn và độc lập với lợi nhuận. Theo dõi tuổi nợ theo ngày đến hạn và ngày chốt. Phiếu thu chi sai được sửa bằng phiếu đảo liên kết rồi ghi phiếu đúng; không sửa số tiền lịch sử. Hoàn tiền không vượt tiền thực thu/chi còn có thể hoàn. Đảo phiếu hoàn phụ thuộc trước khi đảo khoản gốc.",
            [Permissions.ViewFinance], ["công nợ", "thanh toán", "thu tiền", "chi tiền", "tuổi nợ", "hoàn tiền"]),
        new("planning", "Đọc đề xuất nhập hàng",
            "Tồn khả dụng bằng tồn thực tế trừ toàn bộ hàng giữ chỗ. Tồn dự kiến bằng tồn khả dụng cộng đơn mua chắc chắn đến hạn, trừ nhu cầu bán chưa giữ hàng trong kỳ. Không trừ lại nhu cầu đã giữ. Khi chạm điểm đặt hàng, đề xuất bù đến mục tiêu sau khi trừ lượng mua đã có kế hoạch, áp MOQ và bội số. Không có chính sách thì không tự đoán lượng mua. Tạo đơn mua chỉ tạo nháp và kiểm tra lại dữ liệu; không tự duyệt.",
            [Permissions.ViewInventory], ["đề xuất", "hoạch định", "thiếu hàng", "đặt hàng"]),
        new("units", "Quy cách và mã vạch",
            "Chọn đơn vị nhập hoặc bán và hệ số quy đổi; số lượng vận hành lưu theo đơn vị cơ sở. Chứng từ giữ hệ số đã chốt, thay danh mục không sửa lịch sử. Giá nhập hiển thị VND trên đơn vị đang chọn. Barcode gắn cố định sản phẩm, đơn vị và hệ số. Quy cách đổi thì mã đã in không tự đổi nghĩa; cần đăng ký mã mới. Nhập barcode hoặc dùng máy quét bàn phím rồi nhấn Enter, quét lại cùng quy cách cộng một đơn vị nhập.",
            [Permissions.ViewCatalog], ["đơn vị", "quy đổi", "thùng", "barcode", "mã vạch"]),
        new("lots", "Lô, hạn dùng và FEFO",
            "Quản lý lô bật một chiều khi tồn và giữ hàng mọi kho bằng 0, không có đơn mở hoặc phiếu nháp. Nhập ghi mã lô, ngày và số lượng cơ sở; tổng lô khớp dòng hàng. Xuất/chuyển tự chọn lô còn hạn hết sớm trước (FEFO), không thay giá vốn bình quân SKU/kho. Hạn dùng còn hợp lệ đến hết ngày in trên lô theo giờ Việt Nam. Trả hàng cần đúng lô thuộc nguồn đơn, không vượt lượng chưa trả. Kiểm kê ghi 0 nếu lô đang có tồn nhưng thực tế mất hết. Giới hạn 1.000 lô còn tồn trên mỗi SKU/kho.",
            [Permissions.ViewInventory], ["lô", "hạn", "fefo", "truy xuất"]),
        new("reports", "Đọc báo cáo quản trị",
            "Phân biệt giá trị đơn theo ngày lập, doanh thu ghi nhận theo invoice/credit và tiền thực thu theo payment events. Bộ lọc đang áp dụng quyết định bảng, nguồn và tệp Excel; thay trên form chưa áp dụng chưa đổi tệp xuất. Danh mục và ngày nhận dự kiến dùng dữ liệu hiện tại, không giả dữ liệu lịch sử. Thiếu phân bổ giá vốn theo SKU thì để trống, không chia đoán. Mẫu số bằng 0 trả Chưa đủ dữ liệu. Xuất tối đa 5.000 dòng nhóm, vượt ngưỡng phải thu hẹp lọc.",
            [Permissions.ViewReports], ["báo cáo", "doanh thu", "giá vốn", "lợi nhuận", "excel"]),
        new("access", "Tài khoản và phân quyền",
            "Quản trị viên tạo tài khoản theo công việc và gán vai trò phù hợp. Sửa quyền vai trò áp dụng cho cả nhóm. Kiểm tra API, nguồn và tệp xuất theo quyền, không chỉ ẩn nút. Phiên bị thu hồi cần đăng nhập lại; nội dung form đang mở được giữ trong thẻ khi xác thực lại cùng tài khoản. Nhật ký phục vụ truy vết người, thời điểm, thay đổi và lý do; không lưu mật khẩu hoặc token.",
            [Permissions.ManageUsers], ["tài khoản", "vai trò", "quyền", "đăng nhập"])
    ];

    public Task<AssistantSource[]> SourcesAsync(IReadOnlySet<string> grants, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(Guides.Where(guide => guide.Grants.All(grants.Contains)).Select(Source).ToArray());
    }

    public Task<AssistantSource> SourceAsync(string id, IReadOnlySet<string> grants, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var guide = Guides.SingleOrDefault(guide => "workflow." + guide.Section == id && guide.Grants.All(grants.Contains))
            ?? throw ErpException.Missing("assistant_source_missing", "Không tìm thấy tài liệu trong quyền truy cập hiện tại.");
        return Task.FromResult(Source(guide));
    }

    private static AssistantSource Source(Guide guide) => new("workflow." + guide.Section, guide.Title, "knowledge",
        "/tro-ly/tai-lieu/workflow/" + guide.Section, guide.Text, Version);

    public async Task<AssistantEvidenceResponse> BuildAsync(string mode, AssistantAskInput input, IReadOnlySet<string> grants, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (input.Question is not { Length: >= 1 and <= 1_000 } || string.IsNullOrWhiteSpace(input.Question) ||
            input.Intent?.Length > 80 || input.WarehouseId == Guid.Empty || input.ProductId == Guid.Empty || input.PartnerId == Guid.Empty)
            throw ErpException.Invalid("assistant_input", "Nhập câu hỏi tối đa 1.000 ký tự và bộ lọc hợp lệ.");
        ValidateScope(mode, input);
        if (mode == "knowledge") return Knowledge(input, grants);
        var today = BusinessCalendar.DateAt(clock.GetUtcNow().UtcDateTime);
        var end = input.To ?? today;
        var start = input.From ?? new DateOnly(end.Year, end.Month, 1);
        operations.Dates(start, end);
        if (end > today) throw ErpException.Invalid("assistant_dates", "Ngày chốt không được sau hôm nay.");
        return mode switch
        {
            "business" => await Business(input, start, end, grants, ct),
            "inventory" => await Inventory(input, start, end, grants, ct),
            _ => throw new InvalidOperationException("Assistant mode was validated.")
        };
    }

    private static void ValidateScope(string mode, AssistantAskInput input)
    {
        var intent = input.Intent;
        var known = mode switch
        {
            "knowledge" => intent is null || Guides.Any(guide => "workflow." + guide.Section == intent),
            "business" => intent is null or "revenue" or "revenue-comparison" or "top-products" or "aging" or "late-purchases" or "open-orders",
            "inventory" => intent is null or "shortages" or "overstock" or "warehouse-comparison" or "movements" or "slow-stock" or "reconciliation",
            _ => throw ErpException.Invalid("assistant_mode", "Chọn trợ lý kiến thức, kinh doanh hoặc kho.")
        };
        if (!known) throw ErpException.Invalid("assistant_intent", "Chọn kiểu câu hỏi được hỗ trợ trong chế độ này.");
        var usesPeriod = mode == "business" && intent is "revenue" or "revenue-comparison" or "top-products" ||
            mode == "inventory" && intent is "movements" or "slow-stock";
        var usesPositions = usesPeriod || mode == "inventory" && intent is "shortages" or "overstock" or "warehouse-comparison" or "reconciliation";
        var usesPartner = mode == "business" && intent is not null;
        var usesCutoff = usesPeriod || mode == "business" && intent == "aging";
        if (!usesPeriod && input.From is not null || !usesCutoff && input.To is not null ||
            !usesPositions && input.WarehouseId is not null ||
            (!usesPositions || intent is "movements" or "slow-stock") && input.ProductId is not null ||
            !usesPartner && input.PartnerId is not null)
            throw ErpException.Invalid("assistant_filters", "Bộ lọc này chưa được hỗ trợ cho kiểu câu hỏi đã chọn.");
    }

    private static AssistantEvidenceResponse Knowledge(AssistantAskInput input, IReadOnlySet<string> grants)
    {
        var permitted = Guides.Where(guide => guide.Grants.All(grants.Contains));
        var matches = (input.Intent is { Length: > 0 } intent ? permitted.Where(guide => "workflow." + guide.Section == intent)
            : permitted.Where(guide => guide.Terms.Any(term => input.Question.Contains(term, StringComparison.OrdinalIgnoreCase))))
            .Take(4).ToArray();
        return new("Tài liệu nghiệp vụ ERP", null, null, null,
            ["Đoạn hướng dẫn được duy trì cùng phiên bản mã nguồn; không phải dữ liệu giao dịch hay quy định thuế."], [], [],
            matches.Select(Source).ToArray(), matches.SelectMany(guide => guide.Grants).Distinct().ToArray(), matches.Length > 0);
    }

    private async Task<AssistantEvidenceResponse> Business(AssistantAskInput input, DateOnly start, DateOnly end, IReadOnlySet<string> grants, CancellationToken ct)
    {
        var intent = input.Intent;
        if (intent is "revenue" or "revenue-comparison" or "top-products")
        {
            string[] needed = [Permissions.ViewReports, Permissions.ViewSales, Permissions.ViewSensitiveReports];
            Require(grants, needed);
            var top = intent == "top-products";
            var filter = new BiFilter(start, end, input.WarehouseId, input.PartnerId, input.ProductId,
                Group: top ? "product" : "time", Grain: "day", Size: top ? 5_001 : 12);
            var report = await sales.RunAsync(filter, grants, ct);
            var rows = new List<AssistantEvidenceRow>();
            var assumptions = new List<string> { "Doanh thu thuần lấy invoice/credit đã ghi nhận, có trả và đảo tại thời điểm phát sinh; không phải giá trị đơn hoặc tiền thu." };
            var sources = new List<AssistantSource> { Report("report.sales.current", "Phân tích bán hàng trong kỳ", start, end, input, filter.Group!) };
            if (top)
            {
                // ponytail: rank a bounded SQL result set; demand a narrower scope instead of ranking only page one.
                if (report.Total > 5_000) return Insufficient("Hãy thu hẹp kỳ, kho hoặc sản phẩm để xếp hạng đầy đủ.", start, end, needed);
                rows.AddRange(report.Items.Where(row => row.Values.GetValueOrDefault("sources") > 0)
                    .OrderByDescending(row => row.Values.GetValueOrDefault("revenue")).ThenBy(row => row.Key, StringComparer.Ordinal)
                    .Take(12).Select(row => new AssistantEvidenceRow(row.Label, new() { ["revenue"] = row.Values.GetValueOrDefault("revenue") })));
                assumptions.Add("Tối đa 12 sản phẩm theo doanh thu thuần, xếp hạng từ toàn bộ nhóm trong bộ lọc; không cộng số lượng khác đơn vị.");
            }
            else
            {
                var revenue = report.Metrics.Single(metric => metric.Key == "revenue").Value;
                rows.Add(new("Doanh thu kỳ đã chọn", new() { ["revenue"] = revenue }));
                if (intent == "revenue-comparison")
                {
                    var length = end.DayNumber - start.DayNumber + 1;
                    if (start.DayNumber < length || start.AddDays(-length).Year < 1753)
                        return Insufficient("Không đủ khoảng ngày hợp lệ để đối chiếu kỳ liền trước.", start, end, needed);
                    var beforeStart = start.AddDays(-length);
                    var beforeEnd = start.AddDays(-1);
                    var before = await sales.RunAsync(filter with { From = beforeStart, To = beforeEnd }, grants, ct);
                    var prior = before.Metrics.Single(metric => metric.Key == "revenue").Value;
                    rows.Add(new("Doanh thu kỳ liền trước", new() { ["revenue"] = prior }));
                    rows.Add(new("Chênh lệch hai kỳ", new() { ["revenue"] = revenue - prior }));
                    assumptions.Add($"So sánh {length} ngày đã chọn với {beforeStart:yyyy-MM-dd}–{beforeEnd:yyyy-MM-dd}, cùng số ngày; không coi kỳ chưa đủ tháng là toàn tháng.");
                    sources.Add(Report("report.sales.previous", "Phân tích bán hàng kỳ trước", beforeStart, beforeEnd, input, filter.Group!));
                }
            }
            return new("Doanh thu đã ghi nhận", start, end, report.AsOfUtc, assumptions.ToArray(),
                [new("revenue", "Doanh thu thuần", "vnd")], rows.ToArray(), sources.ToArray(), needed);
        }
        if (intent == "aging")
        {
            string[] needed = [Permissions.ViewFinance];
            Require(grants, needed);
            var aging = await finance.AgingAsync(null, FinanceDirection.Receivable, ct, end);
            var rows = aging.Where(row => input.PartnerId is null || row.PartnerId == input.PartnerId)
                .Where(row => row.Days1To30 + row.Days31To60 + row.Days61To90 + row.DaysOver90 > 0)
                .OrderByDescending(row => row.Days1To30 + row.Days31To60 + row.Days61To90 + row.DaysOver90).ThenBy(row => row.PartnerId).Take(12).ToArray();
            return new("Khách hàng còn nợ quá hạn", null, end, clock.GetUtcNow().UtcDateTime,
                ["Tuổi nợ căn cứ ngày đến hạn tại cuối ngày chốt theo giờ Việt Nam; tối đa 12 khách có số nợ quá hạn lớn nhất, không phải tổng công nợ toàn bộ."],
                [new("overdue", "Nợ quá hạn", "vnd"), new("balance", "Còn phải thu", "vnd")],
                rows.Select(row => new AssistantEvidenceRow(row.PartnerName, new() { ["overdue"] = row.Days1To30 + row.Days31To60 + row.Days61To90 + row.DaysOver90, ["balance"] = row.Balance })).ToArray(),
                [new("finance.aging", "Tuổi nợ phải thu tại ngày chốt", "report", input.PartnerId is { } partner
                    ? $"/tai-chinh?direction=1&tab=statement&partnerId={partner:D}&asOfDate={end:yyyy-MM-dd}"
                    : $"/tai-chinh?direction=1&tab=aging&asOfDate={end:yyyy-MM-dd}")], needed);
        }
        if (intent is "late-purchases" or "open-orders")
        {
            var kind = intent == "late-purchases" || !grants.Contains(Permissions.ViewSales) ? OrderKind.Purchase : OrderKind.Sales;
            var grant = kind == OrderKind.Purchase ? Permissions.ViewPurchasing : Permissions.ViewSales;
            Require(grants, [grant]);
            var late = intent == "late-purchases";
            var list = await orders.ListAsync(kind, input.PartnerId, 1, 12, ct, status: late ? null : OrderStatus.Approved, onlyOverdue: late);
            var selected = list.Items.AsEnumerable();
            if (!late)
            {
                var partial = await orders.ListAsync(kind, input.PartnerId, 1, 12, ct, status: OrderStatus.Partial);
                selected = selected.Concat(partial.Items);
            }
            var open = selected.DistinctBy(row => row.Id).OrderByDescending(row => row.Id).Take(12).ToArray();
            var path = kind == OrderKind.Purchase ? "/mua-hang" : "/ban-hang";
            return new("Đơn đang cần xử lý", null, null, clock.GetUtcNow().UtcDateTime,
                ["Trạng thái đơn và ngày dự kiến hiện tại, tối đa 12 đơn gần nhất; không tái dựng trạng thái theo kỳ báo cáo.",
                 late ? "Đơn mua đã duyệt/đang nhận có ngày dự kiến trước hôm nay." : "Đơn đã duyệt và đơn đang giao hoặc nhận một phần."],
                [new("orders", "Đơn", "count")], open.Select(row => new AssistantEvidenceRow(row.Number + " · " + row.PartnerName, new() { ["orders"] = 1 })).ToArray(),
                open.Select(row => new AssistantSource($"order.{row.Id}", row.Number, "report", $"{path}/{row.Id}")).ToArray(), [grant], open.Length > 0);
        }
        return Insufficient("Chọn phân tích doanh thu, khách hàng quá hạn hoặc đơn đang cần xử lý.", start, end, []);
    }

    private async Task<AssistantEvidenceResponse> Inventory(AssistantAskInput input, DateOnly start, DateOnly end, IReadOnlySet<string> grants, CancellationToken ct)
    {
        Require(grants, [Permissions.ViewInventory]);
        if (input.Intent == "shortages")
        {
            var data = await planning.ListAsync(input.WarehouseId, input.ProductId, null, null, null, null, true, null, 1, 12, ct);
            return new("Nguy cơ thiếu hàng và đề xuất nhập", data.BusinessDate, data.UntilDate, data.AsOfUtc,
                ["Tối đa 12 vị trí theo thứ tự báo cáo hoạch định, không phải dự báo thống kê. Hàng đã giữ không bị trừ thêm lần nữa; đơn mua nháp do hoạch định được theo dõi riêng.",
                 "Đề xuất bằng 0 khi thiếu chính sách hoặc chưa đủ điều kiện; trợ lý không tạo hay duyệt đơn mua."],
                [new("available", "Khả dụng", "quantity"), new("projected", "Tồn dự kiến", "quantity"), new("recommendation", "Đề xuất nhập", "quantity")],
                data.Items.Select(row => new AssistantEvidenceRow(row.Sku + " · " + row.WarehouseName + " (" + row.UnitName + ")", new()
                { ["available"] = row.Available, ["projected"] = row.Projected, ["recommendation"] = row.RecommendationQuantity })).ToArray(),
                [new("inventory.planning", "Nguồn và công thức hoạch định", "report", "/hoach-dinh-ton-kho" + PositionQuery(input))], [Permissions.ViewInventory]);
        }
        if (input.Intent == "overstock")
        {
            var data = await planning.ListAsync(input.WarehouseId, input.ProductId, null, null, null, null, false, null, 1, 12, ct, onlyExcess: true);
            return new("Tồn thực tế vượt mức tối đa", null, null, data.AsOfUtc,
                ["Chỉ xét vị trí có chính sách đang áp dụng. Số vượt bằng tồn thực tế hiện tại trừ mức tối đa, theo đơn vị cơ sở mỗi SKU.",
                 $"Hiển thị {data.Items.Length}/{data.Total} vị trí; các vị trí thiếu chính sách không được đánh giá."],
                [new("onHand", "Tồn thực tế", "quantity"), new("maximum", "Mức tối đa", "quantity"), new("excess", "Tồn vượt", "quantity")],
                data.Items.Select(row => new AssistantEvidenceRow($"{row.Sku} · {row.WarehouseName} ({row.UnitName})", new()
                { ["onHand"] = row.OnHand, ["maximum"] = row.Policy!.Maximum, ["excess"] = row.OnHand - row.Policy.Maximum })).ToArray(),
                data.Items.Select((row, i) => new AssistantSource($"inventory.overstock.{i + 1}", $"{row.Sku} · {row.WarehouseName}", "report",
                    $"/hoach-dinh-ton-kho/{row.WarehouseId:D}/{row.ProductId:D}")).ToArray(), [Permissions.ViewInventory], data.Items.Length > 0);
        }
        if (input.Intent == "warehouse-comparison")
        {
            if (input.ProductId is null) return Insufficient("Chọn một sản phẩm để so tồn cùng đơn vị cơ sở giữa các kho.", null, null, [Permissions.ViewInventory]);
            var data = await inventory.GetPageAsync(input.WarehouseId, input.ProductId, null, false, 1, 12, ct);
            return new("Tồn sản phẩm giữa các kho hiện tại", null, null, clock.GetUtcNow().UtcDateTime,
                ["Cùng một SKU và đơn vị cơ sở; tối đa 12 kho. Số giữ hàng/khả dụng là hiện tại, không phải số dư lịch sử."],
                [new("onHand", "Tồn thực tế", "quantity"), new("reserved", "Giữ hàng", "quantity"), new("available", "Khả dụng", "quantity")],
                data.Items.Select(row => new AssistantEvidenceRow(row.Sku + " · " + row.WarehouseName, new() { ["onHand"] = row.OnHand, ["reserved"] = row.Reserved, ["available"] = row.Available })).ToArray(),
                [new("inventory.positions", "Tồn kho hiện tại", "report", "/ton-kho" + PositionQuery(input))], [Permissions.ViewInventory]);
        }
        if (input.Intent == "slow-stock")
        {
            Require(grants, [Permissions.ViewReports]);
            var data = await operations.StockAsync(start, end, input.WarehouseId, "slow", 1, 12, ct);
            return new("Tồn ít luân chuyển", start, end, clock.GetUtcNow().UtcDateTime,
                ["Tối đa 12 vị trí còn tồn mà không có biến động trong 90 ngày trước ngày chốt; số lượng theo đơn vị cơ sở của từng SKU, không cộng khác đơn vị."],
                [new("closing", "Tồn cuối kỳ", "quantity")], data.Items.Select(row => new AssistantEvidenceRow(row.Sku + " · " + row.Warehouse, new() { ["closing"] = row.Closing })).ToArray(),
                [new("inventory.slow", "Báo cáo ít luân chuyển", "report", $"/bao-cao?filter=slow&from={start:yyyy-MM-dd}&to={end:yyyy-MM-dd}" + (input.WarehouseId is { } w ? "&warehouseId=" + w : ""))],
                [Permissions.ViewInventory, Permissions.ViewReports]);
        }
        if (input.Intent == "movements")
        {
            string[] needed = [Permissions.ViewInventory, Permissions.ViewReports];
            Require(grants, needed);
            var data = await operations.StockAsync(start, end, input.WarehouseId, "all", 1, 12, ct);
            return new("Biến động nhập xuất tồn", start, end, clock.GetUtcNow().UtcDateTime,
                ["Số đầu kỳ, nhập, xuất và cuối kỳ lấy từ sổ kho đã ghi nhận, gồm chuyển kho, điều chỉnh, kiểm kê, trả và đảo.",
                 $"Hiển thị {data.Items.Count}/{data.Total} vị trí SKU/kho. Mỗi dòng dùng đơn vị cơ sở của SKU; không cộng số lượng giữa các SKU."],
                [new("opening", "Tồn đầu kỳ", "quantity"), new("received", "Nhập trong kỳ", "quantity"),
                 new("issued", "Xuất trong kỳ", "quantity"), new("closing", "Tồn cuối kỳ", "quantity")],
                data.Items.Select(row => new AssistantEvidenceRow($"{row.Sku} · {row.Warehouse} ({row.UnitName})", new()
                { ["opening"] = row.Opening, ["received"] = row.Received, ["issued"] = row.Issued, ["closing"] = row.Closing })).ToArray(),
                [new("inventory.movements", "Báo cáo nhập xuất tồn", "report", $"/bao-cao?filter=all&from={start:yyyy-MM-dd}&to={end:yyyy-MM-dd}" +
                    (input.WarehouseId is { } warehouse ? $"&warehouseId={warehouse:D}" : ""))], needed, data.Items.Count > 0);
        }
        if (input.Intent == "reconciliation")
        {
            Require(grants, [Permissions.ViewReports]);
            var data = await inventory.ReconciliationAsync(input.WarehouseId, input.ProductId, 1, 12, ct);
            return new("Đối soát tồn hiện tại", null, null, clock.GetUtcNow().UtcDateTime,
                ["Kiểm tra tồn tổng, ledger và giữ hàng hiện tại; tối đa 12 vị trí lỗi. Không có dòng lỗi nghĩa là chưa thấy chênh lệch trong phạm vi đã kiểm tra, không phải quyền sửa dữ liệu."],
                [new("onHand", "Tồn thực tế", "quantity"), new("ledger", "Tổng ledger", "quantity"), new("reserved", "Giữ hàng", "quantity"), new("sourceReserved", "Giữ trên đơn", "quantity")],
                data.Items.Select(row => new AssistantEvidenceRow(row.Sku + " · " + row.Warehouse, new() { ["onHand"] = row.OnHand, ["ledger"] = row.LedgerQuantity, ["reserved"] = row.Reserved, ["sourceReserved"] = row.OrderReservations })).ToArray(),
                [new("inventory.reconciliation", "Đối soát tồn và nguồn đơn", "report", "/bao-cao?view=reconciliation" + PositionQuery(input).Replace('?', '&'))],
                [Permissions.ViewInventory, Permissions.ViewReports]);
        }
        return Insufficient("Chọn nguy cơ thiếu, tồn vượt mức, nhập xuất tồn, ít luân chuyển, so kho cùng SKU hoặc đối soát.", start, end, [Permissions.ViewInventory]);
    }

    private static void Require(IReadOnlySet<string> grants, string[] needed)
    {
        if (!needed.All(grants.Contains)) throw ErpException.Forbidden("assistant_evidence_forbidden", "Câu hỏi cần quyền xem dữ liệu nguồn tương ứng. Liên hệ quản trị viên nếu cần quyền này.");
    }

    private static AssistantEvidenceResponse Insufficient(string reason, DateOnly? start, DateOnly? end, string[] needed) =>
        new("Chưa đủ dữ liệu", start, end, null, [reason], [], [], [], needed, false);

    private static string PositionQuery(AssistantAskInput input)
    {
        var parts = new List<string>();
        if (input.WarehouseId is { } w) parts.Add("warehouseId=" + w.ToString("D"));
        if (input.ProductId is { } p) parts.Add("productId=" + p.ToString("D"));
        return parts.Count == 0 ? "" : "?" + string.Join('&', parts);
    }

    private static AssistantSource Report(string id, string title, DateOnly start, DateOnly end, AssistantAskInput input, string group)
    {
        var path = $"/phan-tich?view=sales&from={start:yyyy-MM-dd}&to={end:yyyy-MM-dd}&group={group}&grain=day";
        if (input.WarehouseId is { } warehouse) path += "&warehouseId=" + warehouse.ToString("D");
        if (input.ProductId is { } product) path += "&productId=" + product.ToString("D");
        if (input.PartnerId is { } partner) path += "&partnerId=" + partner.ToString("D");
        return new(id, title, "report", path);
    }
}
