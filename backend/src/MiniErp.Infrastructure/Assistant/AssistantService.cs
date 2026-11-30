using System.Data;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MiniErp.Application;
using MiniErp.Application.Assistant;
using MiniErp.Application.Auth;
using MiniErp.Application.Reporting;
using MiniErp.Domain;
using MiniErp.Domain.Assistant;
using MiniErp.Infrastructure.Persistence;

namespace MiniErp.Infrastructure.Assistant;

public sealed class AssistantService(ErpDbContext db, IIdentityService identity, IAssistantEvidence evidence,
    AssistantProvider provider, AssistantDispatch dispatch, IOptions<AssistantSettings> options, TimeProvider clock)
{
    private static readonly string[] Modes = ["knowledge", "business", "inventory"];
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private AssistantSettings Settings => options.Value;
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public AssistantAvailability Status() => new(Settings.Enabled, Settings.Configured, Modes);

    public async Task<AssistantConversationRow> CreateAsync(Guid owner, AssistantCreateInput input, CancellationToken ct)
    {
        var title = input.Mode switch
        {
            "knowledge" => "Tra cứu tài liệu",
            "business" => "Phân tích kinh doanh",
            "inventory" => "Phân tích kho",
            _ => throw ErpException.Invalid("assistant_mode", "Chọn chế độ trợ lý hợp lệ.")
        };
        await using var tx = await QuotaTransactionAsync(ct);
        var utc = Now;
        var day = BusinessCalendar.DateAt(utc);
        var start = BusinessCalendar.StartUtc(day);
        var until = BusinessCalendar.StartUtc(day.AddDays(1));
        if (await db.Set<AssistantConversation>().CountAsync(x => x.OwnerId == owner &&
            x.CreatedAtUtc >= start && x.CreatedAtUtc < until, ct) >= 100)
            throw Quota();
        var conversation = new AssistantConversation { OwnerId = owner, Mode = input.Mode,
            Title = $"{title} · {day:dd/MM/yyyy}", CreatedAtUtc = utc };
        db.Add(conversation);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Row(conversation);
    }

    public async Task<Page<AssistantConversationRow>> ListAsync(Guid owner, int page, int size, CancellationToken ct)
    {
        var query = db.Set<AssistantConversation>().AsNoTracking().Where(x => x.OwnerId == owner);
        var count = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(x => x.CreatedAtUtc).ThenByDescending(x => x.Id).Skip((page - 1) * size).Take(size).ToArrayAsync(ct);
        return new(rows.Select(Row).ToArray(), page, size, count);
    }

    public async Task<AssistantDetail> DetailAsync(Guid owner, Guid conversationId, int page, int size, CancellationToken ct)
    {
        var conversation = await OwnedConversation(owner, conversationId, ct);
        await ExpireAsync(conversationId, ct);
        var query = OwnedTurns(owner, conversationId);
        var count = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(x => x.CreatedAtUtc).ThenByDescending(x => x.Id).Skip((page - 1) * size).Take(size).ToArrayAsync(ct);
        var grants = await GrantsAsync(owner, ct);
        return new(Row(conversation), new(rows.Select(x => Visible(x, grants)).ToArray(), page, size, count));
    }

    public async Task<AssistantTurnResponse> GetAsync(Guid owner, Guid conversationId, Guid id, CancellationToken ct, bool byRequest = false)
    {
        var source = await OwnedTurn(owner, conversationId, id, ct, byRequest);
        await ExpireAsync(conversationId, ct);
        return await CurrentAsync(owner, conversationId, source.Id, ct);
    }

    public async Task<AssistantTurnResponse> AskAsync(Guid owner, Guid conversationId, AssistantAskInput input, CancellationToken ct)
    {
        var conversation = await OwnedConversation(owner, conversationId, ct);
        var question = input.Question?.Trim();
        var intent = input.Intent?.Trim().ToLowerInvariant();
        if (input.RequestId == Guid.Empty || question is not { Length: >= 2 and <= 1000 } ||
            question.Any(c => char.IsControl(c) && c is not ('\t' or '\r' or '\n')) ||
            intent is { Length: > 40 } || (intent is not null && intent.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('_' or '-' or '.'))) ||
            input.WarehouseId == Guid.Empty || input.ProductId == Guid.Empty || input.PartnerId == Guid.Empty)
            throw ErpException.Invalid("assistant_input", "Nhập câu hỏi từ 2 đến 1000 ký tự và bộ lọc hợp lệ.");
        var normalized = input with { Question = question, Intent = string.IsNullOrEmpty(intent) ? null : intent };
        var hash = DocumentFingerprint.Compute(normalized);
        var prior = await OwnedTurns(owner, conversationId).SingleOrDefaultAsync(x => x.RequestId == input.RequestId, ct);
        if (prior is not null)
        {
            RequireReplay(prior, hash);
            await ExpireAsync(conversationId, ct);
            return await CurrentAsync(owner, conversationId, prior.Id, ct);
        }

        var grants = await GrantsAsync(owner, ct);
        var facts = await evidence.BuildAsync(conversation.Mode, normalized, grants, ct);
        var required = facts.RequiredGrants.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        if (!required.All(grants.Contains)) throw AccessChanged();
        var json = JsonSerializer.Serialize(facts, Json);
        if (json.Length > 24_576 || facts.Sources.Length > 30 || facts.Sources.Any(x => !SafeSource(x)) ||
            facts.Sources.Select(x => x.Id).Distinct(StringComparer.Ordinal).Count() != facts.Sources.Length)
            throw ErpException.Invalid("assistant_evidence_limit", "Thu hẹp phạm vi để có bộ nguồn hợp lệ và đủ nhỏ.");

        byte[]? payload = null;
        string? noCall = null;
        if (!facts.Sufficient || facts.Sources.Length == 0) noCall = "insufficient_evidence";
        else if (!Settings.Enabled || !Settings.Configured) noCall = "provider_disabled";
        else
        {
            payload = provider.Prepare(question, facts);
            if (payload.Length > Settings.MaxInputBytes)
            {
                payload = null;
                noCall = "evidence_too_large";
            }
        }

        Guid turnId;
        await using (var tx = await QuotaTransactionAsync(ct))
        {
            prior = await OwnedTurns(owner, conversationId).SingleOrDefaultAsync(x => x.RequestId == input.RequestId, ct);
            if (prior is not null)
            {
                RequireReplay(prior, hash);
                await ExpireAsync(conversationId, ct);
                var replay = Visible(await OwnedTurn(owner, conversationId, prior.Id, ct), await GrantsAsync(owner, ct));
                await tx.CommitAsync(ct);
                return replay;
            }
            if (!required.All((await GrantsAsync(owner, ct)).Contains)) throw AccessChanged();
            await ExpireAsync(conversationId, ct);
            if (await OwnedTurns(owner, conversationId).AnyAsync(x => x.Status == AssistantStatus.Pending || x.Status == AssistantStatus.Running, ct))
                throw ErpException.Conflict("assistant_active", "Cuộc trò chuyện đã có lượt đang xử lý.");
            var now = Now;
            var reserve = payload is null ? 0 : Settings.ReservedCostUsd;
            var day = BusinessCalendar.DateAt(now);
            var dayStart = BusinessCalendar.StartUtc(day);
            var dayEnd = BusinessCalendar.StartUtc(day.AddDays(1));
            if (await db.Set<AssistantTurn>().CountAsync(x => x.Conversation.OwnerId == owner &&
                x.CreatedAtUtc >= dayStart && x.CreatedAtUtc < dayEnd, ct) >= 1_000)
                throw Quota();
            if (payload is not null) await RequireBudgetAsync(owner, now, now, reserve, ct);
            var turn = new AssistantTurn
            {
                ConversationId = conversationId, RequestId = input.RequestId, PayloadHash = hash, Question = question,
                CreatedAtUtc = now, DeadlineUtc = now.AddSeconds(payload is null ? 0 : Settings.TimeoutSeconds + 5),
                CompletedAtUtc = payload is null ? now : null, ReservedCostUsd = reserve, EvidenceJson = json,
                RequiredGrantsJson = JsonSerializer.Serialize(required, Json), Outcome = noCall,
                Status = payload is not null ? AssistantStatus.Pending :
                    noCall == "insufficient_evidence" ? AssistantStatus.Completed : AssistantStatus.Failed
            };
            db.Add(turn);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            turnId = turn.Id;
        }
        if (payload is null) return await CurrentAsync(owner, conversationId, turnId, ct);

        // Register before marking Running so an arriving Stop always races the same cancellation source and SQL CAS.
        using var stop = new CancellationTokenSource();
        dispatch.Register(turnId, stop);
        try
        {
            if (!await StartAsync(owner, conversationId, turnId, required, ct))
                return await CurrentAsync(owner, conversationId, turnId, ct);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(Settings.TimeoutSeconds), clock);
            using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(stop.Token, timeout.Token);
            ProviderResult result;
            try
            {
                cancellation.Token.ThrowIfCancellationRequested();
                result = await provider.CompleteAsync(payload, facts.Sources.Select(x => x.Id).ToHashSet(StringComparer.Ordinal), cancellation.Token)
                    .WaitAsync(cancellation.Token);
            }
            catch (OperationCanceledException)
            {
                result = new(null, null, null, false, stop.IsCancellationRequested ? "stopped" : "provider_timeout");
            }
            catch (Exception error) when (error is HttpRequestException or IOException or InvalidOperationException)
            {
                result = new(null, null, null, false, "provider_failed");
            }
            // Stop and expired deadlines own terminal state even if a handler completes later.
            using var finish = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await FinishAsync(owner, conversationId, turnId, required, result, finish.Token);
            return await CurrentAsync(owner, conversationId, turnId, ct);
        }
        finally { dispatch.Remove(turnId); }
    }

    public async Task<AssistantTurnResponse> StopAsync(Guid owner, Guid conversationId, Guid id, CancellationToken ct)
    {
        await OwnedTurn(owner, conversationId, id, ct);
        await ExpireAsync(conversationId, ct);
        var now = Now;
        var changed = await OwnedTurns(owner, conversationId).Where(x => x.Id == id &&
                (x.Status == AssistantStatus.Pending || x.Status == AssistantStatus.Running))
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, AssistantStatus.Stopped).SetProperty(x => x.Outcome, "stopped")
                .SetProperty(x => x.CompletedAtUtc, now), ct);
        if (changed != 0) await dispatch.CancelAsync(id);
        return await CurrentAsync(owner, conversationId, id, ct);
    }

    public async Task<AssistantTurnResponse> FeedbackAsync(Guid owner, Guid conversationId, Guid id, AssistantFeedbackInput input, CancellationToken ct)
    {
        if (input.Vote is not (null or 1 or -1)) throw ErpException.Invalid("assistant_vote", "Phản hồi cần là 1, -1 hoặc bỏ chọn.");
        await using var tx = new DocumentTransaction(db, await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct));
        var turn = await OwnedTurn(owner, conversationId, id, ct);
        var grants = await GrantsAsync(owner, ct);
        if (!HasAccess(turn, grants)) throw AccessChanged();
        if (turn.Status != AssistantStatus.Completed || turn.Answer is null) throw ErpException.Conflict("assistant_feedback_unavailable", "Lượt chưa có câu trả lời để đánh giá.");
        await OwnedTurns(owner, conversationId).Where(x => x.Id == id).ExecuteUpdateAsync(s => s.SetProperty(x => x.Vote, input.Vote), ct);
        await tx.CommitAsync(ct);
        return await CurrentAsync(owner, conversationId, id, ct);
    }

    public async Task<AssistantSource[]> KnowledgeAsync(Guid owner, CancellationToken ct) =>
        await evidence.SourcesAsync(await GrantsAsync(owner, ct), ct);

    public async Task<AssistantSource> SourceAsync(Guid owner, string id, CancellationToken ct) =>
        await evidence.SourceAsync(id, await GrantsAsync(owner, ct), ct);

    private async Task<bool> StartAsync(Guid owner, Guid conversation, Guid id, string[] required, CancellationToken ct)
    {
        await using var tx = await QuotaTransactionAsync(ct);
        await ExpireAsync(conversation, ct);
        var candidate = OwnedTurns(owner, conversation).Where(x => x.Id == id && x.Status == AssistantStatus.Pending);
        var now = Now;
        if (!required.All((await GrantsAsync(owner, ct)).Contains))
        {
            await candidate.ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, AssistantStatus.Failed)
                .SetProperty(x => x.Outcome, "permissions_revoked").SetProperty(x => x.CompletedAtUtc, now), ct);
            await tx.CommitAsync(ct);
            return false;
        }
        var turn = await candidate.SingleOrDefaultAsync(ct);
        if (turn is null) return false;
        try { await RequireBudgetAsync(owner, turn.CreatedAtUtc, now, turn.ReservedCostUsd, ct, turn.Id); }
        catch (ErpException error) when (error.Code == "assistant_quota")
        {
            await candidate.ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, AssistantStatus.Failed)
                .SetProperty(x => x.Outcome, "quota_unavailable").SetProperty(x => x.CompletedAtUtc, now), ct);
            await tx.CommitAsync(ct);
            return false;
        }
        var updated = await candidate.ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, AssistantStatus.Running)
            .SetProperty(x => x.AttemptedAtUtc, now).SetProperty(x => x.DeadlineUtc, now.AddSeconds(Settings.TimeoutSeconds)), ct);
        await tx.CommitAsync(ct);
        return updated == 1;
    }

    private async Task FinishAsync(Guid owner, Guid conversation, Guid id, string[] required, ProviderResult result, CancellationToken ct)
    {
        await using var tx = await QuotaTransactionAsync(ct);
        var allowed = required.All((await GrantsAsync(owner, ct)).Contains);
        var now = Now;
        var outcome = allowed ? result.Outcome : "permissions_revoked";
        var status = outcome == "provider_timeout" ? AssistantStatus.Unknown : outcome is null ? AssistantStatus.Completed : AssistantStatus.Failed;
        var answer = allowed ? result.Answer : null;
        var citations = allowed && result.CitationIds is not null ? JsonSerializer.Serialize(result.CitationIds, Json) : null;
        if (result.BudgetAnomaly)
            await OwnedTurns(owner, conversation).Where(x => x.Id == id && x.AttemptedAtUtc != null)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.BudgetAnomaly, true).SetProperty(x => x.ActualCostUsd, result.ActualCostUsd), ct);
        await OwnedTurns(owner, conversation).Where(x => x.Id == id && x.Status == AssistantStatus.Running && x.DeadlineUtc > now)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, status).SetProperty(x => x.Outcome, outcome)
                .SetProperty(x => x.CompletedAtUtc, now).SetProperty(x => x.Answer, answer).SetProperty(x => x.CitationIdsJson, citations)
                .SetProperty(x => x.ActualCostUsd, result.ActualCostUsd), ct);
        await ExpireAsync(conversation, ct);
        await tx.CommitAsync(ct);
    }

    private async Task RequireBudgetAsync(Guid owner, DateTime admittedAt, DateTime now, decimal reserve, CancellationToken ct, Guid? ignore = null)
    {
        var day = BusinessCalendar.DateAt(admittedAt);
        var today = BusinessCalendar.StartUtc(day);
        var until = BusinessCalendar.StartUtc(day.AddDays(1));
        var baseQuery = db.Set<AssistantTurn>().AsNoTracking().Where(x => x.Id != ignore);
        var booked = baseQuery.Where(x => x.CreatedAtUtc >= today && x.CreatedAtUtc < until &&
            (x.AttemptedAtUtc != null || x.Status == AssistantStatus.Pending && x.DeadlineUtc > now));
        var own = booked.Where(x => x.Conversation.OwnerId == owner);
        var minute = now.AddMinutes(-1);
        if (await booked.AnyAsync(x => x.BudgetAnomaly, ct) || await booked.CountAsync(ct) >= Settings.GlobalCallsPerDay ||
            await own.CountAsync(ct) >= Settings.UserCallsPerDay ||
            await baseQuery.CountAsync(x => x.Conversation.OwnerId == owner &&
                (x.AttemptedAtUtc >= minute || (x.Status == AssistantStatus.Pending && x.CreatedAtUtc >= minute && x.DeadlineUtc > now)), ct) >= Settings.UserCallsPerMinute ||
            await booked.SumAsync(x => x.ActualCostUsd ?? x.ReservedCostUsd, ct) + reserve > Settings.GlobalDailyBudgetUsd ||
            await own.SumAsync(x => x.ActualCostUsd ?? x.ReservedCostUsd, ct) + reserve > Settings.UserDailyBudgetUsd)
            throw Quota();
    }

    private async Task<DocumentTransaction> QuotaTransactionAsync(CancellationToken ct)
    {
        var tx = new DocumentTransaction(db, await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct));
        try { await db.LockDocumentRequestAsync("MiniErp.AssistantQuota", ct); return tx; }
        catch { await tx.DisposeAsync(); throw; }
    }

    private Task ExpireAsync(Guid conversationId, CancellationToken ct)
    {
        var now = Now;
        return db.Set<AssistantTurn>().Where(x => x.ConversationId == conversationId &&
            (x.Status == AssistantStatus.Pending || x.Status == AssistantStatus.Running) && x.DeadlineUtc <= now)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, AssistantStatus.Unknown)
                .SetProperty(x => x.Outcome, "dispatch_unknown").SetProperty(x => x.CompletedAtUtc, now), ct);
    }

    private async Task<AssistantConversation> OwnedConversation(Guid owner, Guid id, CancellationToken ct) =>
        await db.Set<AssistantConversation>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.OwnerId == owner, ct)
        ?? throw ErpException.Missing("assistant_conversation_missing", "Không tìm thấy cuộc trò chuyện.");

    private IQueryable<AssistantTurn> OwnedTurns(Guid owner, Guid id) =>
        db.Set<AssistantTurn>().AsNoTracking().Where(x => x.ConversationId == id && x.Conversation.OwnerId == owner);

    private async Task<AssistantTurn> OwnedTurn(Guid owner, Guid conversation, Guid id, CancellationToken ct, bool byRequest = false) =>
        await OwnedTurns(owner, conversation).SingleOrDefaultAsync(x => byRequest ? x.RequestId == id : x.Id == id, ct)
        ?? throw ErpException.Missing("assistant_turn_missing", "Không tìm thấy lượt hỏi.");

    private async Task<AssistantTurnResponse> CurrentAsync(Guid owner, Guid conversation, Guid id, CancellationToken ct) =>
        Visible(await OwnedTurn(owner, conversation, id, ct), await GrantsAsync(owner, ct));

    private async Task<HashSet<string>> GrantsAsync(Guid owner, CancellationToken ct) =>
        ((await identity.GetProfileAsync(owner, ct))?.Permissions ?? []).ToHashSet(StringComparer.Ordinal);

    private static bool SafeSource(AssistantSource source) =>
        source.Id is { Length: >= 1 and <= 80 } && source.Id.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_') &&
        (source.Href is null || source.Href is { Length: >= 2 and <= 1000 } href && href[0] == '/' && href[1] != '/' &&
            !href.Contains('\\') && !href.Any(char.IsControl));

    private static void RequireReplay(AssistantTurn prior, string hash)
    {
        if (prior.PayloadHash != hash) throw ErpException.Conflict("assistant_request_conflict", "Mã yêu cầu đã dùng cho dữ liệu khác.");
    }

    private static bool HasAccess(AssistantTurn turn, IReadOnlySet<string> grants) =>
        (JsonSerializer.Deserialize<string[]>(turn.RequiredGrantsJson, Json) ?? []).All(grants.Contains);

    private static ErpException AccessChanged() => ErpException.Forbidden("assistant_permissions_revoked", "Quyền xem nguồn của lượt hỏi đã thay đổi.");

    private static ErpException Quota() => ErpException.Conflict("assistant_quota", "Đã hết hạn mức trợ lý trong khung thời gian hiện tại.");

    private static AssistantTurnResponse Visible(AssistantTurn turn, IReadOnlySet<string> grants)
    {
        var allowed = HasAccess(turn, grants);
        return new(turn.Id, turn.RequestId, turn.Status.ToString().ToLowerInvariant(), allowed ? turn.Outcome : null, Utc(turn.CreatedAtUtc),
            turn.CompletedAtUtc is { } date ? Utc(date) : null, !allowed, allowed ? turn.Question : null, allowed ? turn.Answer : null,
            allowed && turn.CitationIdsJson is not null ? JsonSerializer.Deserialize<string[]>(turn.CitationIdsJson, Json) : null,
            allowed && turn.EvidenceJson is not null ? JsonSerializer.Deserialize<AssistantEvidenceResponse>(turn.EvidenceJson, Json) : null, allowed ? turn.Vote : null);
    }

    private static AssistantConversationRow Row(AssistantConversation conversation) =>
        new(conversation.Id, conversation.Mode, conversation.Title, Utc(conversation.CreatedAtUtc));

    private static DateTime Utc(DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Utc);
}
