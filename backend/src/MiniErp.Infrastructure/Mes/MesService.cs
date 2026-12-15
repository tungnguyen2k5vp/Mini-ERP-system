using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using MiniErp.Application;
using MiniErp.Application.Mes;
using MiniErp.Domain;
using MiniErp.Domain.Catalog;
using MiniErp.Domain.Mes;
using MiniErp.Infrastructure.Persistence;

namespace MiniErp.Infrastructure.Mes;

public sealed class MesService(ErpDbContext db, TimeProvider clock)
{
    private const string OrderAudit = "MesOrder";
    private const string EventAudit = "MesEvent";
    private const int DefaultPageSize = 25;
    private DateTimeOffset Now => clock.GetUtcNow().ToUniversalTime();

    public static MesStation[] Stations => [Station(MesStage.Assembly), Station(MesStage.Inspection), Station(MesStage.Packaging)];

    public async Task<Page<MesProductChoice>> ProductsAsync(string? search, int page, int size, CancellationToken ct, bool includeInactive = false)
    {
        var skip = Offset(page, size, search);
        var products = db.Products.AsNoTracking().Where(x => includeInactive || x.IsActive);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var text = search.Trim();
            products = products.Where(x => x.Sku.Contains(text) || x.Name.Contains(text));
        }
        var total = await products.CountAsync(ct);
        var items = await ProductRows(products.OrderBy(x => x.Sku).ThenBy(x => x.Id).Skip(skip).Take(size)).ToArrayAsync(ct);
        return new(items, page, size, total);
    }

    public async Task<MesEventInput?> SampleEventAsync(int orderId, CancellationToken ct)
    {
        await OrderRowAsync(orderId, ct);
        var serial = await db.Set<ProductionSerial>().AsNoTracking().Where(x => x.OrderId == orderId && x.Stage != MesStage.Completed)
            .OrderBy(x => x.Code).FirstOrDefaultAsync(ct);
        return serial is null ? null : new(Guid.NewGuid(), serial.Code, MesRules.StationCode(serial.Stage), MesOutcome.Pass);
    }

    public async Task<Page<MesOrderRow>> ListAsync(string? search, MesOrderStatus? status, int page, int size, CancellationToken ct)
    {
        var skip = Offset(page, size, search);
        var orders = db.Set<ProductionOrder>().AsNoTracking();
        if (status is { } state)
        {
            if (!Enum.IsDefined(state)) throw ErpException.Invalid("invalid_mes_status", "Trạng thái lệnh không hợp lệ.");
            orders = orders.Where(x => x.Status == state);
        }
        if (!string.IsNullOrWhiteSpace(search))
        {
            var text = search.Trim();
            var number = text.StartsWith("MO-", StringComparison.OrdinalIgnoreCase) ? text[3..] : text;
            int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out var id);
            orders = orders.Where(x => x.Id == id || x.Sku.Contains(text) || x.ProductName.Contains(text));
        }
        var total = await orders.CountAsync(ct);
        var items = await OrderRows(orders.OrderByDescending(x => x.Id).Skip(skip).Take(size)).ToArrayAsync(ct);
        return new(items, page, size, total);
    }

    public async Task<MesOrderDetail> CreateAsync(MesOrderInput input, RequestActor actor, CancellationToken ct)
    {
        var userId = RequireActor(actor);
        if (input.RequestId == Guid.Empty || input.ProductId == Guid.Empty)
            throw ErpException.Invalid("invalid_mes_order", "Cần mã yêu cầu và sản phẩm.");
        if (input.Serials is not { Length: >= 1 and <= MesRules.MaxSerials })
            throw ErpException.Invalid("invalid_mes_manifest", $"Nhập từ 1 đến {MesRules.MaxSerials} serial.");
        var codes = input.Serials.Select(MesRules.NormalizeSerial).Order(StringComparer.Ordinal).ToArray();
        if (codes.Distinct(StringComparer.Ordinal).Count() != codes.Length)
            throw ErpException.Invalid("invalid_mes_manifest", "Danh sách có serial trùng sau khi chuẩn hóa.");
        var note = MesRules.NormalizeText(input.Note, "invalid_mes_note", "Ghi chú");
        var hash = Fingerprint(new { input.ProductId, Serials = codes, Note = note });

        await using var tx = await BeginWriteAsync(ct);
        await db.LockDocumentRequestAsync("MiniErp.MesOrderRequest:" + input.RequestId, ct);
        var existing = await db.Set<ProductionOrder>().AsNoTracking().SingleOrDefaultAsync(x => x.RequestId == input.RequestId, ct);
        if (existing is not null)
        {
            if (existing.CreatedBy != userId || existing.PayloadHash != hash)
                throw ErpException.Conflict("request_id_conflict", "Mã yêu cầu đã dùng cho nội dung hoặc người lập khác.");
            await LockOrderAsync(existing.Id, ct);
            var replay = await DetailAsync(existing.Id, null, null, 1, DefaultPageSize, ct);
            await tx.CommitAsync(ct);
            return replay;
        }

        await LockKeysAsync("MiniErp.MesSerial:", codes, ct);
        if (await db.Set<ProductionSerial>().AnyAsync(x => codes.Contains(x.Code), ct))
            throw DuplicateSerial();
        var product = await ProductRows(db.Products.FromSqlInterpolated($"""
            SELECT * FROM catalog.Products WITH (HOLDLOCK) WHERE Id={input.ProductId} AND IsActive=1
            """).AsNoTracking()).SingleOrDefaultAsync(ct)
            ?? throw ErpException.Invalid("invalid_mes_product", "Chọn sản phẩm đang hoạt động.");

        var order = new ProductionOrder(input.RequestId, hash, userId, product.Id, product.Sku, product.Name,
            product.UnitName, codes, note, Now);
        db.Add(order);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException e) when (e.InnerException is SqlException { Number: 2601 or 2627 }) { throw DuplicateSerial(); }
        db.AuditEntries.Add(AuditEntry.Change(actor, order.CreatedAtUtc.UtcDateTime, "CreateMesOrder", OrderAudit,
            OrderKey(order.Id), null, Snapshot(order)));
        await db.SaveChangesAsync(ct);
        var detail = await DetailAsync(order.Id, null, null, 1, DefaultPageSize, ct);
        await tx.CommitAsync(ct);
        return detail;
    }

    public async Task<MesOrderDetail> DetailAsync(int id, string? search, MesStage? stage, int page, int size, CancellationToken ct)
    {
        var skip = Offset(page, size, search);
        await using var tx = await db.BeginDocumentReadAsync(ct);
        var order = await OrderRowAsync(id, ct);
        var serials = db.Set<ProductionSerial>().AsNoTracking().Where(x => x.OrderId == id);
        if (stage is { } requestedStage)
        {
            if (!Enum.IsDefined(requestedStage)) throw ErpException.Invalid("invalid_mes_stage", "Công đoạn không hợp lệ.");
            serials = serials.Where(x => x.Stage == requestedStage);
        }
        if (!string.IsNullOrWhiteSpace(search))
        {
            var text = search.Trim().ToUpperInvariant();
            serials = serials.Where(x => x.Code.Contains(text));
        }
        var total = await serials.CountAsync(ct);
        var items = await SerialRows(serials.OrderBy(x => x.Code).Skip(skip).Take(size)).ToArrayAsync(ct);
        if (tx is not null) await tx.CommitAsync(ct);
        return new(order, new(items, page, size, total));
    }

    public async Task<MesOrderDetail> CommandAsync(int id, string action, MesOrderCommand input, RequestActor actor, CancellationToken ct)
    {
        var userId = RequireActor(actor);
        var (auditAction, requestedStatus) = action switch
        {
            "release" => ("ReleaseMesOrder", MesOrderStatus.Released),
            "cancel" => ("CancelMesOrder", MesOrderStatus.Cancelled),
            _ => throw ErpException.Invalid("invalid_mes_command", "Chọn phát hành hoặc hủy lệnh.")
        };
        if (input.Version is not { Length: 8 })
            throw ErpException.Invalid("invalid_version", "Cần phiên bản hợp lệ của lệnh sản xuất.");
        var version = Convert.ToBase64String(input.Version);
        var reason = MesRules.NormalizeText(input.Reason, "invalid_mes_cancellation_reason", "Lý do");
        if (action == "cancel" && reason is null)
            throw ErpException.Invalid("invalid_mes_cancellation_reason", "Nhập lý do hủy lệnh sản xuất.");

        await using var tx = await BeginWriteAsync(ct);
        await LockOrderAsync(id, ct);
        var order = await LockedOrderAsync(id, ct);
        var key = OrderKey(id);
        var prior = order.Status == requestedStatus
            ? await db.AuditEntries.AsNoTracking().SingleOrDefaultAsync(x => x.Entity == OrderAudit &&
                x.EntityId == key && x.Action == auditAction && x.InputVersion == version && x.UserId == userId, ct)
            : null;
        var replay = prior is not null && prior.Reason == reason;
        if (!replay)
        {
            if (!order.Version.AsSpan().SequenceEqual(input.Version))
                throw ErpException.Conflict("stale_version", "Lệnh sản xuất đã thay đổi. Tải lại trước khi thử lại.");
            var before = Snapshot(order);
            var now = Now;
            if (action == "release") order.Release(now);
            else order.Cancel(reason, await db.Set<ProductionSerial>().AnyAsync(x => x.OrderId == id && x.Sequence != 0, ct), now);
            db.AuditEntries.Add(AuditEntry.Change(actor, now.UtcDateTime, auditAction, OrderAudit, key, before, Snapshot(order),
                reason, version));
            await db.SaveChangesAsync(ct);
        }
        var detail = await DetailAsync(id, null, null, 1, DefaultPageSize, ct);
        await tx.CommitAsync(ct);
        return detail;
    }

    public async Task<MesSerialTrace> SerialAsync(Guid id, int page, int size, CancellationToken ct)
    {
        var skip = Offset(page, size);
        var serials = db.Set<ProductionSerial>().AsNoTracking().Where(x => x.Id == id);
        // OrderId cannot change; acquire the header read before serial/history locks.
        var orderId = await serials.Select(x => (int?)x.OrderId).SingleOrDefaultAsync(ct) ?? throw MissingSerial();
        await using var tx = await db.BeginDocumentReadAsync(ct);
        var order = await OrderRowAsync(orderId, ct);
        var serial = await SerialRows(serials).SingleAsync(ct);
        var items = await EventRows(db.Set<ProductionEvent>().AsNoTracking().Where(x => x.SerialId == id)
            .OrderByDescending(x => x.Sequence).Skip(skip).Take(size)).ToArrayAsync(ct);
        if (tx is not null) await tx.CommitAsync(ct);
        return new(order, serial, new(items, page, size, serial.Sequence));
    }

    public async Task<MesEventRow> EventAsync(Guid eventId, CancellationToken ct) =>
        await EventRows(db.Set<ProductionEvent>().AsNoTracking().Where(x => x.Id == eventId)).SingleOrDefaultAsync(ct)
        ?? throw ErpException.Missing("mes_event_missing", "Không tìm thấy sự kiện sản xuất.");

    public async Task<MesBatchResult> RecordAsync(int orderId, MesEventInput[] inputs, RequestActor actor, string ingress,
        CancellationToken ct, IReadOnlyList<int>? sourceLines = null)
    {
        if (inputs is not { Length: >= 1 and <= MesRules.MaxEvents })
            throw ErpException.Invalid("invalid_mes_batch", $"Cần từ 1 đến {MesRules.MaxEvents} sự kiện.");
        if (ingress is not ("api" or "csv")) throw new ArgumentOutOfRangeException(nameof(ingress));
        if (sourceLines is not null && sourceLines.Count != inputs.Length)
            throw new ArgumentException("Source line count must match event count.", nameof(sourceLines));
        var userId = RequireActor(actor);
        var events = new NormalizedEvent[inputs.Length];
        for (var index = 0; index < inputs.Length; index++)
        {
            try { events[index] = NormalizeEvent(inputs[index], orderId, userId); }
            catch (ErpException e) when (sourceLines is not null || inputs.Length > 1) { throw WithRow(e, index, sourceLines); }
        }

        await using var tx = await BeginWriteAsync(ct);
        var eventIds = events.Select(x => x.Id).Distinct().ToArray();
        // Lock source identities globally before the order; process results in input order.
        await LockKeysAsync("MiniErp.MesEvent:", eventIds.Select(x => x.ToString("D")).Order(StringComparer.Ordinal).ToArray(), ct);
        await LockOrderAsync(orderId, ct);
        var order = await LockedOrderAsync(orderId, ct);
        var known = await db.Set<ProductionEvent>().AsNoTracking().Where(x => eventIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, ct);
        var newCodes = events.Where(x => !known.ContainsKey(x.Id)).Select(x => x.Code).Distinct(StringComparer.Ordinal).ToArray();
        var orderSerials = db.Set<ProductionSerial>().Where(x => x.OrderId == orderId);
        var positions = await orderSerials.Where(x => newCodes.Contains(x.Code)).ToDictionaryAsync(x => x.Code, StringComparer.Ordinal, ct);
        var actorName = await db.Users.Where(x => x.Id == userId).Select(x => x.DisplayName).SingleOrDefaultAsync(ct)
            ?? throw ErpException.Forbidden("mes_actor_required", "Cần người dùng hợp lệ để thực hiện thao tác.");

        var results = new MesEventResult[events.Length];
        var created = 0;
        var newlyCompleted = 0;
        DateTimeOffset? latestPackagingPass = null;
        for (var index = 0; index < events.Length; index++)
        {
            var input = events[index];
            try
            {
                if (known.TryGetValue(input.Id, out var prior))
                {
                    if (prior.OrderId != orderId || prior.PayloadHash != input.Hash)
                        throw ErpException.Conflict("mes_event_id_conflict", "UUID sự kiện đã dùng cho nội dung hoặc người ghi khác.");
                    results[index] = new(EventRow(prior, input.Code, actorName), true);
                    continue;
                }

                var released = order.RequireReleased();
                if (!positions.TryGetValue(input.Code, out var serial)) throw MissingSerial();
                var entry = serial.Record(input.Id, input.StationCode, input.Outcome, input.Hash, userId,
                    input.OccurredAt, Now, released, input.Note, ingress);
                db.Add(entry);
                var row = EventRow(entry, input.Code, actorName);
                db.AuditEntries.Add(AuditEntry.Change(actor, entry.RecordedAtUtc.UtcDateTime, "RecordMesEvent",
                    EventAudit, entry.Id.ToString("D"), null, row));
                known.Add(entry.Id, entry);
                results[index] = new(row, false);
                created++;
                if (serial.Stage == MesStage.Completed)
                {
                    newlyCompleted++;
                    if (latestPackagingPass is null || entry.RecordedAtUtc > latestPackagingPass)
                        latestPackagingPass = entry.RecordedAtUtc;
                }
            }
            catch (ErpException e) when (sourceLines is not null || inputs.Length > 1) { throw WithRow(e, index, sourceLines); }
        }

        if (latestPackagingPass is { } completedAt)
        {
            var previouslyCompleted = orderSerials.AsNoTracking().Where(x => x.Stage == MesStage.Completed);
            var completedCount = await previouslyCompleted.CountAsync(ct) + newlyCompleted;
            if (completedCount == order.PlannedQuantity)
            {
                var previousLast = await previouslyCompleted.MaxAsync(x => x.LastRecordedAtUtc, ct);
                if (previousLast is { } previous && previous > completedAt) completedAt = previous;
                var before = Snapshot(order);
                order.CompleteIfReady(completedCount, completedAt);
                db.AuditEntries.Add(AuditEntry.Change(actor, completedAt.UtcDateTime, "CompleteMesOrder", OrderAudit,
                    OrderKey(orderId), before, Snapshot(order)));
            }
        }
        if (created > 0) await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new(created, results.Length - created, results);
    }

    private static MesStation Station(MesStage stage)
    {
        var label = MesRules.StageName(stage);
        return new(MesRules.StationCode(stage), $"Trạm {label.ToLowerInvariant()}", stage, label);
    }

    private static IQueryable<MesProductChoice> ProductRows(IQueryable<Product> query) => query.Select(product =>
        new MesProductChoice(product.Id, product.Sku, product.Name, product.Unit.Name, product.UnitId, product.IsActive));

    private static IQueryable<MesOrderRow> OrderRows(IQueryable<ProductionOrder> query) => query.Select(x =>
        new MesOrderRow(x.Id, MesRules.OrderNumber(x.Id), x.ProductId, x.Sku, x.ProductName, x.UnitName, x.PlannedQuantity,
            x.Serials.Count(s => s.Stage == MesStage.Completed), x.Serials.Count(s => s.LastOutcome == MesOutcome.Fail),
            x.Serials.Any(s => s.Sequence != 0), x.Status, x.Note, x.CancellationReason, x.CreatedAtUtc, x.ReleasedAtUtc,
            x.CompletedAtUtc, x.CancelledAtUtc, x.Version));

    private static IQueryable<MesSerialRow> SerialRows(IQueryable<ProductionSerial> query) => query.Select(x =>
        new MesSerialRow(x.Id, x.OrderId, x.Code, x.Stage, x.StageAttempts, x.Sequence,
            x.LastOutcome, x.LastOccurredAtUtc, x.LastRecordedAtUtc, x.Version));

    private IQueryable<MesEventRow> EventRows(IQueryable<ProductionEvent> query) =>
        from entry in query
        join serial in db.Set<ProductionSerial>().AsNoTracking() on new { Id = entry.SerialId, entry.OrderId }
            equals new { serial.Id, serial.OrderId }
        join actor in db.Users.AsNoTracking() on entry.ActorId equals actor.Id
        select EventRow(entry, serial.Code, actor.DisplayName);

    private static MesEventRow EventRow(ProductionEvent entry, string code, string actor) =>
        new(entry.Id, entry.OrderId, MesRules.OrderNumber(entry.OrderId), entry.SerialId, code,
            entry.Stage, MesRules.StageName(entry.Stage), entry.StationCode, entry.Outcome, entry.Attempt, entry.Sequence,
            entry.OccurredAtUtc, entry.RecordedAtUtc, actor, entry.Note, entry.Ingress);

    private async Task<MesOrderRow> OrderRowAsync(int id, CancellationToken ct) =>
        await OrderRows(db.Set<ProductionOrder>().AsNoTracking().Where(x => x.Id == id)).SingleOrDefaultAsync(ct) ?? throw MissingOrder();

    private async Task<ProductionOrder> LockedOrderAsync(int id, CancellationToken ct) =>
        await db.Set<ProductionOrder>().FromSqlInterpolated($"SELECT * FROM mes.ProductionOrders WITH (UPDLOCK,HOLDLOCK) WHERE Id={id}")
            .SingleOrDefaultAsync(ct) ?? throw MissingOrder();

    private async Task<DocumentTransaction> BeginWriteAsync(CancellationToken ct)
    {
        if (db.ChangeTracker.HasChanges())
            throw new InvalidOperationException("Save pending changes before starting an MES command.");
        db.ChangeTracker.Clear();
        return new(db, await db.Database.BeginTransactionAsync(ct));
    }

    private Task LockOrderAsync(int id, CancellationToken ct) =>
        db.LockDocumentRequestAsync("MiniErp.MesOrder:" + OrderKey(id), ct);

    private Task LockKeysAsync(string prefix, string[] orderedKeys, CancellationToken ct)
    {
        if (orderedKeys.Length == 1) return db.LockDocumentRequestAsync(prefix + orderedKeys[0], ct);
        // One database round trip for a bounded, deterministically ordered batch of application locks.
        return db.Database.ExecuteSqlInterpolatedAsync($"""
            DECLARE @resource nvarchar(255), @result int;
            DECLARE mes_keys CURSOR LOCAL FAST_FORWARD FOR
                SELECT CONCAT({prefix}, [value]) FROM OPENJSON({JsonSerializer.Serialize(orderedKeys)})
                ORDER BY CONVERT(int, [key]);
            OPEN mes_keys;
            FETCH NEXT FROM mes_keys INTO @resource;
            WHILE @@FETCH_STATUS=0
            BEGIN
                EXEC @result = sys.sp_getapplock @Resource=@resource, @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=10000;
                IF @result < 0 THROW 51001, 'MES request lock could not be acquired.', 1;
                FETCH NEXT FROM mes_keys INTO @resource;
            END;
            CLOSE mes_keys;
            DEALLOCATE mes_keys;
            """, ct);
    }

    private static NormalizedEvent NormalizeEvent(MesEventInput? input, int orderId, Guid actorId)
    {
        if (input is null || input.EventId == Guid.Empty)
            throw ErpException.Invalid("invalid_mes_event_id", "Cần UUID của sự kiện.");
        if (input.Outcome is not (MesOutcome.Pass or MesOutcome.Fail))
            throw ErpException.Invalid("invalid_mes_outcome", "Kết quả cần là PASS hoặc FAIL.");
        var serial = MesRules.NormalizeSerial(input.Serial);
        var station = MesRules.NormalizeStation(input.StationCode);
        var occurred = MesRules.ParseStationTime(input.OccurredAtUtc);
        var note = MesRules.NormalizeText(input.Note, "invalid_mes_note", "Ghi chú");
        var hash = Fingerprint(new { OrderId = orderId, ActorId = actorId, Serial = serial, Station = station,
            input.Outcome, OccurredAtUtc = occurred, Note = note });
        return new(input.EventId, serial, station, input.Outcome, occurred, note, hash);
    }

    private sealed record NormalizedEvent(Guid Id, string Code, string StationCode, MesOutcome Outcome,
        DateTimeOffset? OccurredAt, string? Note, string Hash);

    private static object Snapshot(ProductionOrder x) => new
    {
        x.ProductId, x.Sku, x.ProductName, x.UnitName, x.PlannedQuantity, x.Status, x.Note, x.CancellationReason,
        x.CreatedAtUtc, x.ReleasedAtUtc, x.CompletedAtUtc, x.CancelledAtUtc
    };

    private static int Offset(int page, int size, string? search = null)
    {
        if (page is < 1 or > 100_000 || size is < 1 or > 100 || search?.Length > 120)
            throw ErpException.Invalid("invalid_paging", "Tham số tìm kiếm hoặc phân trang không hợp lệ.");
        return (page - 1) * size;
    }

    private static string Fingerprint<T>(T message) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(message)));
    private static string OrderKey(int id) => id.ToString(CultureInfo.InvariantCulture);
    private static Guid RequireActor(RequestActor actor) => actor.UserId is { } id && id != Guid.Empty ? id
        : throw ErpException.Forbidden("mes_actor_required", "Cần người dùng hợp lệ để thực hiện thao tác.");
    private static ErpException WithRow(ErpException error, int index, IReadOnlyList<int>? sourceLines) =>
        new(error.Kind, error.Code, $"Dòng {sourceLines?[index] ?? index + 1} · {error.Message}");
    private static ErpException MissingOrder() => ErpException.Missing("mes_order_missing", "Không tìm thấy lệnh sản xuất.");
    private static ErpException MissingSerial() => ErpException.Missing("mes_serial_missing", "Không tìm thấy serial trong lệnh sản xuất.");
    private static ErpException DuplicateSerial() => ErpException.Conflict("mes_serial_conflict", "Có serial đã được cấp cho lệnh sản xuất khác.");
}
