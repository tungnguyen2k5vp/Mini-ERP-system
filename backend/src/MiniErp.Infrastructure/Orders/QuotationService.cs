using Microsoft.EntityFrameworkCore;
using MiniErp.Application;
using MiniErp.Application.Orders;
using MiniErp.Application.Reporting;
using MiniErp.Domain;
using MiniErp.Domain.Catalog;
using MiniErp.Domain.Orders;
using MiniErp.Infrastructure.Persistence;

namespace MiniErp.Infrastructure.Orders;

public sealed class QuotationService(ErpDbContext db, OrderService orders, PricingService prices, TimeProvider clock, OrderApprovalPolicy approval)
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;
    private DateOnly Today => BusinessCalendar.DateAt(Now);
    private static string Number(int id) => $"QT-{id:000000}";

    public async Task<Page<QuotationRow>> ListAsync(string? search, int page, int size, CancellationToken ct)
    {
        var query = db.Quotations.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var text = search.Trim();
            int.TryParse(text.Replace("QT-", "", StringComparison.OrdinalIgnoreCase), out var number);
            query = query.Where(q => q.Id == number || db.Partners.Any(p => p.Id == q.CustomerId && p.Name.Contains(text)));
        }
        var total = await query.CountAsync(ct);
        var records = await query.OrderByDescending(q => q.Id).Skip((page - 1) * size).Take(size).ToArrayAsync(ct);
        var customerIds = records.Select(q => q.CustomerId).Distinct().ToArray();
        var customers = await db.Partners.Where(p => customerIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Name, ct);
        var ids = records.Select(q => q.Id).ToArray();
        var converted = await db.Orders.Where(o => o.SourceQuotationId != null && ids.Contains(o.SourceQuotationId.Value))
            .ToDictionaryAsync(o => o.SourceQuotationId!.Value, o => o.Id, ct);
        return new(records.Select(q => Row(q, customers[q.CustomerId], converted.GetValueOrDefault(q.Id) is > 0 and var orderId ? orderId : null)).ToArray(), page, size, total);
    }

    public async Task<QuotationDetail> DetailAsync(int id, CancellationToken ct)
    {
        await using var read = await db.BeginDocumentReadAsync(ct);
        var quote = await db.Quotations.FromSqlInterpolated($"SELECT * FROM orders.Quotations WITH (HOLDLOCK) WHERE Id={id}")
            .AsNoTracking().Include(q => q.Lines).SingleOrDefaultAsync(ct)
            ?? throw ErpException.Missing("quotation_missing", "Không tìm thấy báo giá.");
        var customer = await db.Partners.Where(p => p.Id == quote.CustomerId).Select(p => p.Name).SingleAsync(ct);
        var order = await db.Orders.Where(o => o.SourceQuotationId == id).Select(o => (int?)o.Id).SingleOrDefaultAsync(ct);
        var result = new QuotationDetail(Row(quote, customer, order), quote.WarehouseId, quote.DeliveryAddress,
            quote.PaymentTermsDays, quote.Note, quote.CommercialTerms, quote.DiscountPercent, quote.DiscountAmount,
            quote.LineDiscount, quote.DocumentDiscount, quote.Lines.OrderBy(l => l.Sku).Select(l => new QuotationLineResponse(l.ProductId,
                l.Sku, l.ProductName, l.UnitName, l.UnitFactor, l.Quantity, l.UnitPrice, l.DiscountPercent, l.DiscountAmount,
                l.GrossAmount, l.LineDiscount, l.DocumentDiscount, l.NetAmount, l.ReferencePrice,
                l.PriceListId, l.PriceListCode, l.PriceSource, l.BaseUnitId, l.EnteredQuantity, l.EnteredUnitPrice, l.UnitId)).ToArray(), await db.DocumentHistoryAsync("Quotation", id, ct));
        if (read is not null) await read.CommitAsync(ct);
        return result;
    }

    public async Task<QuotationDetail> SaveAsync(int? id, QuotationInput input, RequestActor actor, bool canOverridePrice, CancellationToken ct)
    {
        Validate(input);
        await using var tx = await db.BeginDocumentWriteAsync(ct);
        var result = await SaveInTransactionAsync(id, input, actor, canOverridePrice, Fingerprint(input), ct);
        await tx.CommitAsync(ct);
        return result;
    }

    private async Task<QuotationDetail> SaveInTransactionAsync(int? id, QuotationInput input, RequestActor actor,
        bool canOverridePrice, string hash, CancellationToken ct)
    {
        Validate(input);
        if (actor.UserId is not { } userId) throw ErpException.Forbidden("quotation_actor_required", "Cần người lập báo giá.");
        if (id is null)
        {
            await db.LockDocumentRequestAsync("MiniErp.QuotationRequest:" + input.RequestId, ct);
            var prior = await db.Quotations.AsNoTracking().SingleOrDefaultAsync(q => q.RequestId == input.RequestId, ct);
            if (prior is not null)
            {
                if (prior.CreatePayloadHash != hash || prior.ResponsibleUserId != userId)
                    throw ErpException.Conflict("request_id_conflict", "Mã yêu cầu đã dùng cho nội dung hoặc người lập khác.");
                return await DetailAsync(prior.Id, ct);
            }
        }
        var quote = id is null ? new Quotation { RequestId = input.RequestId, CreatePayloadHash = hash, CreatedAtUtc = Now,
            ResponsibleUserId = userId, ResponsibleName = await db.Users.Where(u => u.Id == userId && !u.IsDisabled).Select(u => u.DisplayName).SingleAsync(ct) }
            : await LockedAsync(id.Value, ct);
        quote.RequireEditable();
        if (id is not null && input.Version != Convert.ToBase64String(quote.Version))
            throw ErpException.Conflict("stale_version", "Báo giá đã thay đổi. Tải lại trước khi sửa.");
        var priceLines = await PriceLinesAsync(input.CustomerId, input.IssueDate, input.Lines, id is null ? null : quote, canOverridePrice, ct);
        var products = await db.Products.AsNoTracking().Include(p => p.Unit).Where(p => input.Lines.Select(l => l.ProductId).Contains(p.Id) && p.IsActive).ToDictionaryAsync(p => p.Id, ct);
        if (products.Count != input.Lines.Length || !await db.Partners.AnyAsync(p => p.Id == input.CustomerId && p.Kind == PartnerKind.Customer && p.IsActive, ct)
            || !await db.Lookups.AnyAsync(w => w.Id == input.WarehouseId && w.Kind == LookupKind.Warehouse && w.IsActive, ct))
            throw ErpException.Invalid("invalid_reference", "Chọn khách hàng, kho và sản phẩm đang sử dụng.");
        var pricing = Calculate(input.Lines, priceLines, input.DiscountPercent, input.DiscountAmount);
        var before = id is null ? null : Snapshot(quote);
        var retainedLabels = quote.Lines.Where(l => quote.CustomerId == input.CustomerId && quote.IssueDate == input.IssueDate &&
            input.Lines.Any(i => i.ProductId == l.ProductId && i.Quantity == (l.EnteredQuantity ?? l.Quantity) &&
                (i.UnitId == l.UnitId || i.UnitId is null && l.UnitId == (l.BaseUnitId ?? l.UnitId)) && !i.RefreshPrice)).ToDictionary(l => l.ProductId);
        quote.Edit();
        if (id is not null) { db.RemoveRange(quote.Lines); await db.SaveChangesAsync(ct); quote.Lines.Clear(); }
        quote.CustomerId = input.CustomerId; quote.WarehouseId = input.WarehouseId; quote.MakerId = userId;
        quote.IssueDate = input.IssueDate; quote.ValidUntil = input.ValidUntil;
        quote.DeliveryAddress = CatalogRules.OptionalText(input.DeliveryAddress); quote.PaymentTermsDays = input.PaymentTermsDays;
        quote.Note = CatalogRules.OptionalText(input.Note); quote.CommercialTerms = CatalogRules.OptionalText(input.CommercialTerms);
        quote.DiscountPercent = input.DiscountPercent; quote.DiscountAmount = input.DiscountAmount;
        quote.GrossAmount = pricing.GrossAmount; quote.LineDiscount = pricing.LineDiscount;
        quote.DocumentDiscount = pricing.DocumentDiscount; quote.NetAmount = pricing.NetAmount; quote.UpdatedAtUtc = Now;
        quote.Lines = input.Lines.Select(l =>
        {
            var product = products[l.ProductId]; var amount = pricing.Lines.Single(a => a.ProductId == l.ProductId);
            var price = priceLines.Single(p => p.ProductId == l.ProductId);
            var retained = retainedLabels.GetValueOrDefault(l.ProductId);
            return new QuotationLine { ProductId = l.ProductId, Sku = retained?.Sku ?? product.Sku, ProductName = retained?.ProductName ?? product.Name, UnitId = price.UnitId,
                UnitName = price.UnitName, UnitFactor = price.UnitFactor, Quantity = UnitConversion.BaseQuantity(l.Quantity, price.UnitFactor),
                UnitPrice = UnitConversion.BasePrice(price.UnitPrice, price.UnitFactor), ReferencePrice = price.ReferencePrice,
                BaseUnitId = retained is null ? product.UnitId : retained.BaseUnitId ?? retained.UnitId,
                EnteredQuantity = l.Quantity, EnteredUnitPrice = price.UnitPrice,
                PriceListId = price.PriceListId, PriceListCode = price.PriceListCode, PriceSource = price.PriceSource,
                DiscountPercent = l.DiscountPercent, DiscountAmount = l.DiscountAmount, GrossAmount = amount.GrossAmount,
                LineDiscount = amount.LineDiscount, DocumentDiscount = amount.DocumentDiscount, NetAmount = amount.NetAmount };
        }).ToList();
        if (id is null) db.Quotations.Add(quote);
        await db.SaveChangesAsync(ct);
        db.AuditEntries.Add(AuditEntry.Change(actor, Now, id is null ? "CreateQuotation" : "EditQuotation", "Quotation", quote.Id.ToString(), before, Snapshot(quote), inputVersion: input.Version));
        await db.SaveChangesAsync(ct);
        var result = await DetailAsync(quote.Id, ct);
        return result;
    }

    public async Task<QuotationPreview> PreviewAsync(QuotationPreviewInput input, bool canOverridePrice, CancellationToken ct)
    {
        if (input.Lines is not { Length: >= 1 and <= 50 } || input.Lines.Any(l => l is null))
            throw ErpException.Invalid("invalid_pricing_lines", "Chọn dòng hàng hợp lệ.");
        await using var read = await db.BeginDocumentReadAsync(ct);
        Quotation? quote = null;
        if (input.QuotationId is { } id)
        {
            quote = await db.Quotations.AsNoTracking().Include(q => q.Lines).SingleOrDefaultAsync(q => q.Id == id, ct)
                ?? throw ErpException.Missing("quotation_missing", "Không tìm thấy báo giá.");
            if (input.Version != Convert.ToBase64String(quote.Version))
                throw ErpException.Conflict("stale_version", "Báo giá đã thay đổi. Nội dung đang nhập vẫn được giữ nguyên.");
        }
        var lines = await PriceLinesAsync(input.CustomerId, input.IssueDate, input.Lines, quote, canOverridePrice, ct);
        var result = new QuotationPreview(Calculate(input.Lines, lines, input.DiscountPercent, input.DiscountAmount), lines);
        if (read is not null) await read.CommitAsync(ct);
        return result;
    }

    private async Task<QuotationPriceLine[]> PriceLinesAsync(Guid customerId, DateOnly date, QuotationLineInput[] input,
        Quotation? quote, bool canOverridePrice, CancellationToken ct)
    {
        bool Keep(QuotationLineInput line, QuotationLine? prior) => prior is not null && quote!.CustomerId == customerId && quote.IssueDate == date &&
            (prior.EnteredQuantity ?? prior.Quantity) == line.Quantity && !line.RefreshPrice &&
            (line.UnitId == prior.UnitId || line.UnitId is null && prior.UnitId == (prior.BaseUnitId ?? prior.UnitId));
        var changed = input.Where(l => !Keep(l, quote?.Lines.SingleOrDefault(p => p.ProductId == l.ProductId))).ToArray();
        var resolved = changed.Length == 0 ? [] : await prices.ResolveAsync(customerId, date, changed.Select(l => new PriceRequestLine(l.ProductId, l.Quantity, l.UnitId)).ToArray(), ct);
        return input.Select(line =>
        {
            var prior = quote?.Lines.SingleOrDefault(l => l.ProductId == line.ProductId);
            var keep = Keep(line, prior);
            var reference = resolved.SingleOrDefault(p => p.ProductId == line.ProductId);
            var result = keep ? new QuotationPriceLine(line.ProductId, prior!.EnteredUnitPrice ?? prior.UnitPrice, prior.ReferencePrice, prior.UnitId,
                prior.UnitName, prior.UnitFactor, prior.PriceListId, prior.PriceListCode, prior.PriceSource)
                : new QuotationPriceLine(line.ProductId, reference!.ReferencePrice, reference.ReferencePrice, reference.UnitId,
                    reference.UnitName, reference.UnitFactor, reference.PriceListId, reference.PriceListCode, reference.PriceSource);
            var actual = line.UnitPrice ?? result.UnitPrice;
            if (!canOverridePrice && actual != result.ReferencePrice && (!keep || actual != (prior!.EnteredUnitPrice ?? prior.UnitPrice)))
                throw ErpException.Forbidden("manual_price_required", "Cần quyền sửa giá báo giá thủ công.");
            result = result with { UnitPrice = actual };
            UnitConversion.BaseQuantity(line.Quantity, result.UnitFactor);
            UnitConversion.BasePrice(actual, result.UnitFactor);
            if ((line.ExpectedUnitPrice is { } expected && expected != actual) ||
                (line.ExpectedUnitId is { } unit && unit != result.UnitId) ||
                (line.ExpectedPricingToken is { } token && token != result.PricingToken))
                throw ErpException.Conflict("pricing_changed", "Giá hoặc đơn vị tính vừa thay đổi. Tính lại báo giá và kiểm tra trước khi lưu.");
            return result;
        }).ToArray();
    }

    private static CommercialTotal Calculate(QuotationLineInput[] input, QuotationPriceLine[] prices, decimal percent, decimal amount) =>
        CommercialPricing.Calculate(input.Select(l => new CommercialLine(l.ProductId, l.Quantity,
            prices.Single(p => p.ProductId == l.ProductId).UnitPrice, l.DiscountPercent, l.DiscountAmount)).ToArray(), percent, amount);

    public async Task<QuotationDetail> TransitionAsync(int id, string action, OrderVersion input, RequestActor actor,
        bool selfApprove, bool aboveLimit, bool highDiscount, CancellationToken ct)
    {
        var reason = CatalogRules.OptionalText(input.Reason);
        if (reason?.Length > 300 || (action is "reject" or "request-revision" or "cancel" && reason is null))
            throw ErpException.Invalid("invalid_reason", "Cần lý do không quá 300 ký tự.");
        await using var tx = await db.BeginDocumentWriteAsync(ct);
        var quote = await LockedAsync(id, ct);
        var prior = await db.AuditEntries.Where(e => e.Entity == "Quotation" && e.EntityId == id.ToString()).OrderByDescending(e => e.Id).FirstOrDefaultAsync(ct);
        if (prior is { InputVersion: not null } && prior.InputVersion == input.Version && prior.Action == action + "Quotation" && prior.UserId == actor.UserId && prior.Reason == reason)
            return await DetailAsync(id, ct);
        if (input.Version != Convert.ToBase64String(quote.Version)) throw ErpException.Conflict("stale_version", "Báo giá đã thay đổi. Tải lại.");
        if (action == "approve")
        {
            var submitter = await db.AuditEntries.Where(e => e.Entity == "Quotation" && e.EntityId == id.ToString() && e.Action == "submitQuotation")
                .OrderByDescending(e => e.Id).Select(e => e.UserId).FirstOrDefaultAsync(ct);
            if (!selfApprove && (quote.ResponsibleUserId == actor.UserId || quote.MakerId == actor.UserId || submitter is null || submitter == actor.UserId))
                throw ErpException.Forbidden("self_approval_required", "Người lập, sửa hoặc gửi duyệt cần người khác phê duyệt.");
            if (approval.ThresholdVnd is { } threshold && quote.NetAmount >= threshold && !aboveLimit)
                throw ErpException.Forbidden("approval_permission_required", "Cần quyền duyệt trên ngưỡng giá trị.");
            if (quote.GrossAmount > 0 && (quote.GrossAmount - quote.NetAmount) * 100 > quote.GrossAmount * 10 && (!highDiscount || reason is null))
                throw ErpException.Forbidden("discount_approval_required", "Chiết khấu trên 10% cần quyền duyệt ngoại lệ và lý do.");
        }
        var before = Snapshot(quote);
        quote.Transition(action, Today); quote.UpdatedAtUtc = Now;
        db.AuditEntries.Add(AuditEntry.Change(actor, Now, action + "Quotation", "Quotation", id.ToString(), before, Snapshot(quote), reason, input.Version));
        await db.SaveChangesAsync(ct);
        var result = await DetailAsync(id, ct); await tx.CommitAsync(ct); return result;
    }

    public async Task<OrderDetail> ConvertAsync(int id, OrderVersion input, RequestActor actor, CancellationToken ct)
    {
        await using var tx = await db.BeginDocumentWriteAsync(ct);
        var quote = await LockedAsync(id, ct);
        var existing = await db.Orders.Where(o => o.SourceQuotationId == id).Select(o => (int?)o.Id).SingleOrDefaultAsync(ct);
        if (existing is { } orderId) return await orders.DetailAsync(orderId, ct);
        if (input.Version != Convert.ToBase64String(quote.Version)) throw ErpException.Conflict("stale_version", "Báo giá đã thay đổi. Tải lại.");
        var before = Snapshot(quote);
        quote.Transition("convert", Today);
        if (await db.Products.FromSqlRaw("SELECT * FROM catalog.Products WITH (HOLDLOCK)").AnyAsync(p => quote.Lines.Select(l => l.ProductId).Contains(p.Id) &&
            !db.Set<QuotationLine>().Any(l => l.QuotationId == id && l.ProductId == p.Id && (l.BaseUnitId ?? l.UnitId) == p.UnitId), ct))
            throw ErpException.Conflict("quotation_unit_changed", "Đơn vị tính đã thay đổi. Nhân bản và duyệt lại báo giá trước khi tạo đơn bán.");
        var created = await orders.CreateAsync(new OrderInput(Guid.NewGuid(), OrderKind.Sales, quote.CustomerId, quote.WarehouseId,
            quote.Note, quote.Lines.Select(l => new OrderLineInput(l.ProductId, l.Quantity, l.UnitPrice)).ToArray()), actor, ct, linked: true, agreedAmount: quote.NetAmount);
        var order = await db.Orders.Include(o => o.Lines).SingleAsync(o => o.Id == created.Order.Id, ct);
        order.SourceQuotationId = id; order.PaymentTermsDays = quote.PaymentTermsDays; order.DeliveryAddress = quote.DeliveryAddress;
        foreach (var line in order.Lines)
        {
            var source = quote.Lines.Single(l => l.ProductId == line.ProductId);
            line.CaptureQuotation(source);
        }
        quote.UpdatedAtUtc = Now;
        db.AuditEntries.Add(AuditEntry.Change(actor, Now, "convertQuotation", "Quotation", id.ToString(), before, Snapshot(quote), inputVersion: input.Version));
        await db.SaveChangesAsync(ct);
        var result = await orders.DetailAsync(order.Id, ct);
        await tx.CommitAsync(ct); return result;
    }

    public async Task<QuotationDetail> CopyAsync(int id, QuotationCopyInput input, RequestActor actor, bool canOverridePrice, CancellationToken ct)
    {
        if (input.RequestId == Guid.Empty) throw ErpException.Invalid("invalid_request_id", "Mã yêu cầu không hợp lệ.");
        var hash = DocumentFingerprint.Compute(new { Operation = "CopyQuotation", SourceId = id, input.Version });
        await using var tx = await db.BeginDocumentWriteAsync(ct);
        await db.LockDocumentRequestAsync("MiniErp.QuotationRequest:" + input.RequestId, ct);
        var prior = await db.Quotations.AsNoTracking().SingleOrDefaultAsync(q => q.RequestId == input.RequestId, ct);
        if (prior is not null)
        {
            if (prior.CreatePayloadHash != hash || prior.ResponsibleUserId != actor.UserId)
                throw ErpException.Conflict("request_id_conflict", "Mã yêu cầu đã dùng cho nội dung hoặc người lập khác.");
            return await DetailAsync(prior.Id, ct);
        }
        await LockedAsync(id, ct);
        var source = await DetailAsync(id, ct);
        if (source.Quotation.Version != input.Version) throw ErpException.Conflict("stale_version", "Báo giá nguồn đã thay đổi. Tải lại trước khi nhân bản.");
        var days = Math.Max(0, source.Quotation.ValidUntil.DayNumber - source.Quotation.IssueDate.DayNumber);
        var today = Today;
        var result = await SaveInTransactionAsync(null, new QuotationInput(input.RequestId, source.Quotation.CustomerId, source.WarehouseId, today, today.AddDays(Math.Min(days, 365)),
            source.DeliveryAddress, source.PaymentTermsDays, source.Note, source.CommercialTerms, source.DiscountPercent, source.DiscountAmount,
            source.Lines.Select(l => new QuotationLineInput(l.ProductId, l.EnteredQuantity ?? l.Quantity, null, l.DiscountPercent, l.DiscountAmount,
                UnitId: l.SelectedUnitId)).ToArray()), actor, canOverridePrice, hash, ct);
        await tx.CommitAsync(ct);
        return result;
    }

    private async Task<Quotation> LockedAsync(int id, CancellationToken ct) =>
        await db.Quotations.FromSqlInterpolated($"SELECT * FROM orders.Quotations WITH (UPDLOCK,HOLDLOCK) WHERE Id={id}")
            .Include(q => q.Lines).SingleOrDefaultAsync(ct) ?? throw ErpException.Missing("quotation_missing", "Không tìm thấy báo giá.");
    private QuotationRow Row(Quotation quote, string customer, int? order) => new(quote.Id, Number(quote.Id), quote.CustomerId,
        customer, quote.EffectiveStatus(Today), quote.IssueDate, quote.ValidUntil, quote.GrossAmount, quote.NetAmount,
        quote.ResponsibleName, Convert.ToBase64String(quote.Version), order);
    private static object Snapshot(Quotation quote) => new { quote.Status, quote.CustomerId, quote.WarehouseId,
        quote.IssueDate, quote.ValidUntil, quote.PaymentTermsDays, quote.GrossAmount, quote.NetAmount };
    private static string Fingerprint(QuotationInput input) => DocumentFingerprint.Compute(new { input.CustomerId, input.WarehouseId,
        input.IssueDate, input.ValidUntil, DeliveryAddress = CatalogRules.OptionalText(input.DeliveryAddress), input.PaymentTermsDays,
        Note = CatalogRules.OptionalText(input.Note), CommercialTerms = CatalogRules.OptionalText(input.CommercialTerms), input.DiscountPercent,
        input.DiscountAmount, Lines = input.Lines?.OrderBy(l => l.ProductId).Select(l => l.UnitId is null ?
            (object)new { l.ProductId, l.Quantity, l.UnitPrice, l.DiscountPercent, l.DiscountAmount } :
            new { l.ProductId, l.Quantity, l.UnitPrice, l.DiscountPercent, l.DiscountAmount, l.UnitId }).ToArray() });
    private static void Validate(QuotationInput input)
    {
        if (input.RequestId == Guid.Empty || input.CustomerId == Guid.Empty || input.WarehouseId == Guid.Empty || input.IssueDate.Year < 1753 ||
            input.ValidUntil < input.IssueDate || input.ValidUntil.Year > 9998 || input.PaymentTermsDays is < 0 or > 365 ||
            input.Note?.Length > 300 || input.CommercialTerms?.Length > 1000 || input.DeliveryAddress?.Length > 250 ||
            input.Lines is not { Length: >= 1 and <= 50 } || input.Lines.Any(l => l is null))
            throw ErpException.Invalid("invalid_quotation", "Thông tin báo giá, thời hạn hoặc dòng hàng không hợp lệ.");
    }
}
