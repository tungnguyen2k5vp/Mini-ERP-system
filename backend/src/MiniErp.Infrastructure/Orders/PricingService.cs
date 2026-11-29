using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using MiniErp.Application;
using MiniErp.Application.Orders;
using MiniErp.Domain;
using MiniErp.Domain.Catalog;
using MiniErp.Domain.Orders;
using MiniErp.Infrastructure.Persistence;
using MiniErp.Infrastructure.Catalog;

namespace MiniErp.Infrastructure.Orders;

public sealed class PricingService(ErpDbContext db, TimeProvider clock, ProductUnitService unitService)
{
    public async Task<Page<PriceListRow>> ListAsync(string? search, int page, int size, CancellationToken ct)
    {
        var lists = db.Set<PriceList>().AsNoTracking();
        if (search?.Trim() is { Length: > 0 } term)
            lists = lists.Where(x => x.Code.StartsWith(term) || x.Name.Contains(term));
        var total = await lists.CountAsync(ct);
        var rows = await lists.OrderBy(x => x.Code).ThenBy(x => x.Id).Skip((page - 1) * size).Take(size)
            .Select(x => new PriceListRow(x.Id, x.Code, x.Name, x.IsActive, x.ValidFrom, x.ValidUntil, x.Priority,
                x.CustomerId, x.CustomerGroupId, x.Version)).ToArrayAsync(ct);
        return new(rows, page, size, total);
    }

    public async Task<PriceListDetail> DetailAsync(Guid id, CancellationToken ct)
    {
        await using var read = await db.BeginDocumentReadAsync(ct);
        await LockAsync("Shared", ct);
        var list = await db.Set<PriceList>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct)
            ?? throw PriceListMissing();
        var detail = new PriceListDetail(Row(list), await ListTiersAsync(id, ct));
        if (read is not null) await read.CommitAsync(ct);
        return detail;
    }

    public async Task<PriceListDetail> SaveAsync(Guid? id, PriceListInput input, RequestActor actor, CancellationToken ct)
    {
        var userId = RequireActor(actor);
        var data = Normalize(input);
        if (id is null) RequireRequestId(data.RequestId);
        var hash = id is null ? Fingerprint(Snapshot(data, false)) : "";
        var key = id ?? data.RequestId;

        await using var tx = await db.BeginDocumentWriteAsync(ct);
        await LockAsync("Exclusive", ct);
        var list = await db.Set<PriceList>().SingleOrDefaultAsync(x => x.Id == key, ct);
        if (id is null && list is not null)
        {
            RequireReplay(userId, hash, list.CreatedBy, list.CreatePayloadHash);
            var replay = new PriceListDetail(Row(list), await ListTiersAsync(key, ct));
            await tx.CommitAsync(ct);
            return replay;
        }

        if (id is not null) RequireVersion(data.Version, (list ?? throw PriceListMissing()).Version);
        PriceTierInput[] priorRows = list is null ? [] : await ListTiersAsync(key, ct);
        var rowsUnchanged = priorRows.Select(r => r with { UnitFactor = null }).SequenceEqual(data.Rows.Select(r => r with { UnitFactor = null }));
        if (list is null || data.IsActive || !rowsUnchanged ||
            list.CustomerId != data.CustomerId || list.CustomerGroupId != data.CustomerGroupId)
        {
            if (data.CustomerId is { } customerId) await RequireCustomersAsync([customerId], ct);
            if (data.CustomerGroupId is { } groupId && !await db.Set<CustomerGroup>().AnyAsync(x => x.Id == groupId, ct))
                throw GroupMissing();
            var selections = new List<UnitSelection>();
            try
            {
                foreach (var unitGroup in data.Rows.GroupBy(r => r.UnitId))
                    selections.AddRange(await unitService.ResolveManyAsync(unitGroup.Select(r => (r.ProductId, (Guid?)r.UnitId)).Distinct().ToArray(), ct));
            }
            catch (ErpException e) when (e.Kind == FailureKind.Invalid)
            {
                throw ErpException.Invalid("invalid_price_unit", "Chọn sản phẩm và quy cách đang sử dụng.");
            }
            if (data.Rows.Any(row => row.UnitFactor is { } expected && expected != selections.Single(s => s.ProductId == row.ProductId && s.UnitId == row.UnitId).Factor))
                throw ErpException.Conflict("price_unit_changed", "Quy cách đã đổi hệ số. Chọn dùng hệ số hiện hành và kiểm tra lại đơn giá trước khi lưu bảng giá.");
            data = data with { Rows = data.Rows.Select(row => row with { UnitFactor = selections.Single(s => s.ProductId == row.ProductId && s.UnitId == row.UnitId).Factor }).ToArray() };
            rowsUnchanged = priorRows.SequenceEqual(data.Rows);
        }

        var before = list is null ? null : Snapshot(AsInput(list, priorRows));
        list ??= new PriceList { Id = key, CreatedBy = userId, CreatePayloadHash = hash };
        list.Code = data.Code;
        list.Name = data.Name;
        list.IsActive = data.IsActive;
        list.ValidFrom = data.ValidFrom;
        list.ValidUntil = data.ValidUntil;
        list.Priority = data.Priority;
        list.CustomerId = data.CustomerId;
        list.CustomerGroupId = data.CustomerGroupId;
        if (id is null)
            db.Add(list);
        else
        {
            // The header version covers row-only edits too.
            db.Entry(list).Property(x => x.Code).IsModified = true;
        }
        if (!rowsUnchanged)
        {
            if (id is not null) await db.Set<PriceTier>().Where(x => x.PriceListId == key).ExecuteDeleteAsync(ct);
            db.AddRange(data.Rows.Select(x => new PriceTier
            {
                PriceListId = key, ProductId = x.ProductId, UnitId = x.UnitId,
                MinimumQuantity = x.MinimumQuantity, UnitPrice = x.UnitPrice, UnitFactor = x.UnitFactor ?? 1
            }));
        }
        Audit(actor, id is null ? "CreatePriceList" : "UpdatePriceList", "PriceList", key, id is null ? null : data.Version, before, Snapshot(data));
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new(Row(list), data.Rows);
    }

    public async Task<Page<CustomerGroupRow>> ListGroupsAsync(string? search, int page, int size, CancellationToken ct, Guid? includedId = null)
    {
        var groups = db.Set<CustomerGroup>().AsNoTracking();
        if (includedId is { } id)
            groups = groups.Where(x => x.Id == id);
        else if (search?.Trim() is { Length: > 0 } term)
            groups = groups.Where(x => x.Code.StartsWith(term) || x.Name.Contains(term));
        var total = await groups.CountAsync(ct);
        var rows = await groups.OrderBy(x => x.Code).ThenBy(x => x.Id).Skip((page - 1) * size).Take(size)
            .Select(x => new CustomerGroupRow(x.Id, x.Code, x.Name, x.IsActive, x.Version)).ToArrayAsync(ct);
        return new(rows, page, size, total);
    }

    public async Task<CustomerGroupDetail> GroupDetailAsync(Guid id, CancellationToken ct)
    {
        await using var read = await db.BeginDocumentReadAsync(ct);
        await LockAsync("Shared", ct);
        var group = await db.Set<CustomerGroup>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct)
            ?? throw GroupMissing();
        var detail = new CustomerGroupDetail(Row(group), await ListMembersAsync(id, ct));
        if (read is not null) await read.CommitAsync(ct);
        return detail;
    }

    public async Task<CustomerGroupDetail> SaveGroupAsync(Guid? id, CustomerGroupInput input, RequestActor actor, CancellationToken ct)
    {
        var userId = RequireActor(actor);
        if (id is null) RequireRequestId(input.RequestId);
        if (input.CustomerIds is not { Length: <= PricingRules.MaximumGroupMembers } members ||
            members.Contains(Guid.Empty) || members.Distinct().Count() != members.Length)
            throw ErpException.Invalid("invalid_group_members", "Chọn tối đa 30 khách hàng khác nhau.");
        var data = input with
        {
            Code = CatalogRules.NormalizeCode(input.Code ?? ""), Name = PricingRules.Name(input.Name), CustomerIds = members.Order().ToArray()
        };
        var after = new { data.Code, data.Name, data.IsActive, data.CustomerIds };
        var hash = id is null ? Fingerprint(after) : "";
        var key = id ?? data.RequestId;

        await using var tx = await db.BeginDocumentWriteAsync(ct);
        await LockAsync("Exclusive", ct);
        var group = await db.Set<CustomerGroup>().SingleOrDefaultAsync(x => x.Id == key, ct);
        if (id is null && group is not null)
        {
            RequireReplay(userId, hash, group.CreatedBy, group.CreatePayloadHash);
            var replay = new CustomerGroupDetail(Row(group), await ListMembersAsync(key, ct));
            await tx.CommitAsync(ct);
            return replay;
        }
        if (id is not null) RequireVersion(data.Version, (group ?? throw GroupMissing()).Version);
        Guid[] priorMembers = group is null ? [] : await ListMembersAsync(key, ct);
        var membersUnchanged = priorMembers.SequenceEqual(data.CustomerIds);
        if (group is null || data.IsActive || !membersUnchanged) await RequireCustomersAsync(data.CustomerIds, ct);

        var before = group is null ? null : new { group.Code, group.Name, group.IsActive, CustomerIds = priorMembers };
        group ??= new CustomerGroup { Id = key, CreatedBy = userId, CreatePayloadHash = hash };
        group.Code = data.Code;
        group.Name = data.Name;
        group.IsActive = data.IsActive;
        if (id is null)
            db.Add(group);
        else
            db.Entry(group).Property(x => x.Code).IsModified = true;
        if (!membersUnchanged)
        {
            if (id is not null) await db.Set<CustomerGroupMember>().Where(x => x.CustomerGroupId == key).ExecuteDeleteAsync(ct);
            db.AddRange(data.CustomerIds.Select(x => new CustomerGroupMember { CustomerGroupId = key, CustomerId = x }));
        }
        Audit(actor, id is null ? "CreateCustomerGroup" : "UpdateCustomerGroup", "CustomerGroup", key, id is null ? null : data.Version, before, after);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new(Row(group), data.CustomerIds);
    }

    public async Task<ResolvedPrice[]> PreviewResolveAsync(PriceResolveInput input, CancellationToken ct)
    {
        await using var read = await db.BeginDocumentReadAsync(ct);
        var prices = await ResolveAsync(input.CustomerId, input.Date, input.Lines, ct);
        if (read is not null) await read.CommitAsync(ct);
        return prices;
    }

    public async Task<ResolvedPrice[]> ResolveAsync(Guid customerId, DateOnly date, PriceRequestLine[] lines, CancellationToken ct)
    {
        if (date == default || customerId == Guid.Empty)
            throw ErpException.Invalid("invalid_price_context", "Chọn khách hàng và ngày áp dụng giá.");
        if (lines is not { Length: > 0 and <= PricingRules.MaximumResolveLines } ||
            lines.Any(x => x is null || x.ProductId == Guid.Empty) ||
            lines.Select(x => x.ProductId).Distinct().Count() != lines.Length)
            throw ErpException.Invalid("invalid_pricing_lines", "Cần từ 1 đến 50 sản phẩm khác nhau.");
        foreach (var line in lines) PricingRules.Quantity(line.Quantity);

        await LockAsync("Shared", ct);
        await RequireCustomersAsync([customerId], ct);
        var prices = await db.Database.SqlQuery<ResolvedPrice>($"""
            SELECT p.Id AS ProductId, COALESCE(request.UnitId,p.UnitId) UnitId, u.Name AS UnitName,
                   CASE WHEN request.UnitId IS NULL OR request.UnitId=p.UnitId THEN CAST(1 AS decimal(19,4)) ELSE pack.Factor END UnitFactor,
                   COALESCE(chosen.UnitPrice,CAST(ROUND(p.SalePrice * CASE WHEN request.UnitId IS NULL OR request.UnitId=p.UnitId THEN 1 ELSE pack.Factor END,4) AS decimal(28,4))) AS ReferencePrice,
                   chosen.Id AS PriceListId, chosen.Code AS PriceListCode,
                   CASE WHEN chosen.Id IS NULL THEN N'Giá bán sản phẩm'
                        WHEN chosen.CustomerId IS NOT NULL THEN N'Bảng giá khách hàng'
                        WHEN chosen.CustomerGroupId IS NOT NULL THEN N'Bảng giá nhóm khách hàng'
                        ELSE N'Bảng giá chung' END AS PriceSource
            FROM OPENJSON({JsonSerializer.Serialize(lines, JsonSerializerOptions.Web)})
                WITH (ProductId uniqueidentifier '$.productId', Quantity decimal(19,4) '$.quantity',UnitId uniqueidentifier '$.unitId') AS request
            JOIN catalog.Products AS p WITH (HOLDLOCK) ON p.Id = request.ProductId AND p.IsActive = 1
            JOIN catalog.Lookups AS u WITH (HOLDLOCK) ON u.Id = COALESCE(request.UnitId,p.UnitId) AND u.Kind = p.UnitKind AND u.IsActive=1
            LEFT JOIN catalog.ProductUnits pack WITH(HOLDLOCK) ON pack.ProductId=p.Id AND pack.UnitId=request.UnitId AND pack.IsActive=1
            OUTER APPLY (
                SELECT TOP (1) l.Id, l.Code, l.CustomerId, l.CustomerGroupId, tier.UnitPrice
                FROM orders.PriceTiers AS tier
                JOIN orders.PriceLists AS l ON l.Id = tier.PriceListId
                WHERE tier.ProductId = p.Id AND tier.UnitId = COALESCE(request.UnitId,p.UnitId) AND tier.MinimumQuantity <= request.Quantity
                    AND tier.UnitFactor=CASE WHEN request.UnitId IS NULL OR request.UnitId=p.UnitId THEN 1 ELSE pack.Factor END
                    AND l.IsActive = 1 AND l.ValidFrom <= {date} AND (l.ValidUntil IS NULL OR l.ValidUntil >= {date})
                    AND (l.CustomerId = {customerId}
                         OR (l.CustomerId IS NULL AND l.CustomerGroupId IS NULL)
                         OR EXISTS (
                             SELECT 1
                             FROM orders.CustomerGroupMembers AS member
                             JOIN orders.CustomerGroups AS g ON g.Id = member.CustomerGroupId AND g.IsActive = 1
                             WHERE member.CustomerId = {customerId} AND member.CustomerGroupId = l.CustomerGroupId
                         ))
                ORDER BY CASE WHEN l.CustomerId IS NOT NULL THEN 2 WHEN l.CustomerGroupId IS NOT NULL THEN 1 ELSE 0 END DESC,
                    l.Priority DESC, tier.MinimumQuantity DESC, l.ValidFrom DESC, l.Code COLLATE Latin1_General_100_BIN2, l.Id
            ) AS chosen
            WHERE request.UnitId IS NULL OR request.UnitId=p.UnitId OR pack.UnitId IS NOT NULL
            """).ToDictionaryAsync(x => x.ProductId, ct);
        if (prices.Count != lines.Length)
            throw ErpException.Invalid("invalid_price_product", "Chọn sản phẩm đang sử dụng.");
        foreach (var price in prices.Values) CatalogRules.NonNegative(price.ReferencePrice);
        return lines.Select(x => prices[x.ProductId]).ToArray();
    }

    private async Task LockAsync(string mode, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Pricing requires a database transaction.");
        try
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DECLARE @result int;
                EXEC @result = sys.sp_getapplock @Resource='MiniErp.Pricing', @LockMode={mode},
                    @LockOwner='Transaction', @LockTimeout=10000;
                IF @result < 0 THROW 51002, 'Pricing lock could not be acquired.', 1;
                """, ct);
        }
        catch (SqlException e) when (e.Number == 51002)
        {
            throw ErpException.Invalid("pricing_busy", "Đang cập nhật bảng giá. Thử lại sau.");
        }
    }

    private async Task RequireCustomersAsync(Guid[] ids, CancellationToken ct)
    {
        if (ids.Length == 0) return;
        var count = await db.Partners.FromSqlRaw("SELECT * FROM catalog.BusinessPartners WITH (HOLDLOCK)").AsNoTracking()
            .CountAsync(x => ids.Contains(x.Id) && x.Kind == PartnerKind.Customer && x.IsActive, ct);
        if (count != ids.Length)
            throw ErpException.Invalid("invalid_price_customer", "Chọn khách hàng đang sử dụng.");
    }

    private async Task<PriceTierInput[]> ListTiersAsync(Guid id, CancellationToken ct) =>
        (await db.Set<PriceTier>().Where(x => x.PriceListId == id)
            .Select(x => new PriceTierInput(x.ProductId, x.UnitId, x.MinimumQuantity, x.UnitPrice, x.UnitFactor)).ToArrayAsync(ct))
            .OrderBy(x => x.ProductId).ThenBy(x => x.UnitId).ThenBy(x => x.MinimumQuantity).ToArray();

    private async Task<Guid[]> ListMembersAsync(Guid id, CancellationToken ct) =>
        (await db.Set<CustomerGroupMember>().Where(x => x.CustomerGroupId == id).Select(x => x.CustomerId).ToArrayAsync(ct))
            .Order().ToArray();

    private static PriceListInput Normalize(PriceListInput input)
    {
        if (input.ValidFrom == default || input.ValidUntil < input.ValidFrom || input.Priority is < 0 or > 1000)
            throw ErpException.Invalid("invalid_price_list_period", "Kiểm tra ngày áp dụng và mức ưu tiên từ 0 đến 1000.");
        if ((input.CustomerId is not null && input.CustomerGroupId is not null) ||
            input.CustomerId == Guid.Empty || input.CustomerGroupId == Guid.Empty)
            throw ErpException.Invalid("invalid_price_list_target", "Chọn một khách hàng, một nhóm khách hàng hoặc áp dụng chung.");
        if (input.Rows is not { Length: > 0 and <= PricingRules.MaximumTiers } rows ||
            rows.Any(x => x is null || x.ProductId == Guid.Empty || x.UnitId == Guid.Empty))
            throw ErpException.Invalid("invalid_price_tiers", "Cần từ 1 đến 20 mức giá có sản phẩm và đơn vị tính.");
        if (rows.Select(x => (x.ProductId, x.UnitId, x.MinimumQuantity)).Distinct().Count() != rows.Length)
            throw ErpException.Invalid("duplicate_price_tier", "Mức số lượng của cùng sản phẩm và đơn vị tính phải khác nhau.");
        return input with
        {
            Code = CatalogRules.NormalizeCode(input.Code ?? ""),
            Name = PricingRules.Name(input.Name),
            Rows = rows.OrderBy(x => x.ProductId).ThenBy(x => x.UnitId).ThenBy(x => x.MinimumQuantity).Select(row => row with
            {
                MinimumQuantity = Canonical(PricingRules.Quantity(row.MinimumQuantity)),
                UnitPrice = Canonical(CatalogRules.NonNegative(row.UnitPrice))
            }).ToArray()
        };
    }

    private static decimal Canonical(decimal value) =>
        decimal.Parse(value.ToString("0.####", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);

    private static PriceListRow Row(PriceList x) =>
        new(x.Id, x.Code, x.Name, x.IsActive, x.ValidFrom, x.ValidUntil, x.Priority, x.CustomerId, x.CustomerGroupId, x.Version);

    private static PriceListInput AsInput(PriceList x, PriceTierInput[] rows) =>
        new(x.Id, x.Code, x.Name, x.IsActive, x.ValidFrom, x.ValidUntil, x.Priority, x.CustomerId, x.CustomerGroupId, rows, null);

    private static CustomerGroupRow Row(CustomerGroup x) => new(x.Id, x.Code, x.Name, x.IsActive, x.Version);

    private static object Snapshot(PriceListInput x, bool includeFactors = true) => new
    {
        x.Code, x.Name, x.IsActive, x.ValidFrom, x.ValidUntil, x.Priority, x.CustomerId, x.CustomerGroupId,
        Rows = x.Rows.Select(row => includeFactors && row.UnitFactor is not (null or 1m) ? (object)new
        { Product = row.ProductId.ToString("N"), Unit = row.UnitId.ToString("N"), Qty = Canonical(row.MinimumQuantity), Price = Canonical(row.UnitPrice), Factor = row.UnitFactor }
        : new {
            Product = row.ProductId.ToString("N"), Unit = row.UnitId.ToString("N"),
            Qty = Canonical(row.MinimumQuantity), Price = Canonical(row.UnitPrice)
        }).ToArray()
    };

    private void Audit(RequestActor actor, string action, string entity, Guid id, byte[]? version, object? before, object after) =>
        db.AuditEntries.Add(AuditEntry.Change(actor, clock.GetUtcNow().UtcDateTime, action, entity, id.ToString(), before, after,
            inputVersion: version is null ? null : Convert.ToBase64String(version)));

    private static string Fingerprint(object data) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(data, JsonSerializerOptions.Web)));

    private static Guid RequireActor(RequestActor actor) =>
        actor.UserId ?? throw ErpException.Forbidden("price_actor_required", "Cần tài khoản để quản lý bảng giá.");

    private static void RequireRequestId(Guid id)
    {
        if (id == Guid.Empty) throw ErpException.Invalid("missing_request_id", "Cần mã yêu cầu khi tạo mới.");
    }

    private static void RequireReplay(Guid user, string hash, Guid createdBy, string originalHash)
    {
        if (user != createdBy || !string.Equals(hash, originalHash, StringComparison.Ordinal))
            throw ErpException.Conflict("request_id_conflict", "Mã yêu cầu đã dùng cho nội dung hoặc người lập khác.");
    }

    private static void RequireVersion(byte[]? sent, byte[] current)
    {
        if (sent?.Length != 8) throw ErpException.Invalid("missing_version", "Cần gửi phiên bản của bản ghi hiện tại.");
        if (!sent.AsSpan().SequenceEqual(current))
            throw ErpException.Conflict("stale_version", "Bản ghi đã thay đổi. Tải lại trước khi sửa.");
    }

    private static ErpException PriceListMissing() => ErpException.Missing("price_list_missing", "Không tìm thấy bảng giá.");
    private static ErpException GroupMissing() => ErpException.Missing("customer_group_missing", "Không tìm thấy nhóm khách hàng.");
}
