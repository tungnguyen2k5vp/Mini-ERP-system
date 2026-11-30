using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiniErp.Api.Auth;
using MiniErp.Application;
using MiniErp.Application.Assistant;
using MiniErp.Application.Auth;
using MiniErp.Domain.Assistant;
using MiniErp.Infrastructure.Assistant;
using MiniErp.Infrastructure.Persistence;

namespace MiniErp.IntegrationTests;

[Collection("SqlServer")]
public sealed class AssistantTests(ErpFixture fixture)
{
    private static int _address;
    private const string Root = "/api/v1/assistant";
    private const string SalesDoc = "workflow.sales";
    private const string Question = "Các bước giao hàng trên đơn bán?";

    [SqlServerFact]
    public async Task Disabled_state_browses_only_permitted_evidence_without_dispatch_or_charge()
    {
        var fake = new FakeProvider((_, _) => throw new InvalidOperationException("Provider must stay disabled."));
        await using var app = Server(fake, enabled: false);
        using var admin = await LoginAsync(app);
        var status = (await admin.GetFromJsonAsync<AssistantAvailability>(Root + "/status"))!;
        Assert.False(status.Enabled);
        Assert.Equal(new[] { "knowledge", "business", "inventory" }, status.Modes);
        var conversation = await CreateAsync(admin);
        var input = Ask();
        var turn = await AskAsync(admin, conversation, input);
        Assert.Equal("provider_disabled", turn.Outcome);
        var source = Assert.Single(turn.Evidence!.Sources);
        Assert.Equal(SalesDoc, source.Id);
        Assert.Null(turn.Answer);
        Assert.Equal(turn.Id, (await AskAsync(admin, conversation, input)).Id);
        Assert.Equal(0, fake.Calls);
        var recorded = await StoredAsync(app, turn.Id);
        Assert.Null(recorded.AttemptedAtUtc);
        Assert.Equal(0m, recorded.ReservedCostUsd);
        using var viewer = await LoginAsync(app, await UserAsync(admin, "Viewer"));
        var permitted = (await viewer.GetFromJsonAsync<AssistantSource[]>(Root + "/knowledge"))!;
        Assert.DoesNotContain(permitted, x => x.Id == SalesDoc);
        using var denied = await viewer.GetAsync(Root + "/knowledge/workflow/sales");
        Assert.Equal(HttpStatusCode.NotFound, denied.StatusCode);
        var viewerConversation = await CreateAsync(viewer);
        Assert.Equal("insufficient_evidence", (await AskAsync(viewer, viewerConversation, input)).Outcome);
        Assert.Equal(0, fake.Calls);
    }

    [SqlServerFact]
    public async Task Ownership_idempotence_fresh_grants_and_document_source_acl_cover_history_feedback_and_replay()
    {
        await ClearAssistantAsync();
        var fake = new FakeProvider((request, _) =>
        {
            Assert.DoesNotContain("/tro-ly/", request, StringComparison.Ordinal);
            Assert.Contains(SalesDoc, request, StringComparison.Ordinal);
            Assert.Contains(Question, request, StringComparison.Ordinal);
            return Task.FromResult(Response());
        });
        await using var app = Server(fake);
        using var admin = await LoginAsync(app);
        var original = Assert.Single((await admin.GetFromJsonAsync<RoleAccess[]>("/api/v1/roles"))!, x => x.Name == "Viewer");
        const string rolePath = "/api/v1/roles/Viewer";
        var grant = await ReadAsync<RoleAccess>(admin.PutAsJsonAsync(rolePath, new UpdateRoleRequest([.. original.Permissions, Permissions.ViewSales], original.Version)));
        try
        {
            using var owner = await LoginAsync(app, await UserAsync(admin, "Viewer"));
            using var other = await LoginAsync(app, await UserAsync(admin, "Viewer"));
            var conversation = await CreateAsync(owner);
            Assert.DoesNotContain(Question, conversation.Title, StringComparison.Ordinal);
            Assert.DoesNotContain((await other.GetFromJsonAsync<Page<AssistantConversationRow>>(Root + "/conversations"))!.Items,
                x => x.Id == conversation.Id);
            using var foreign = await other.GetAsync(Conversation(conversation));
            Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
            var input = Ask();
            var turn = await AskAsync(owner, conversation, input);
            Assert.Equal("completed", turn.Status);
            Assert.Equal(new[] { SalesDoc }, turn.CitationIds);
            Assert.Equal("Đơn bán giữ hàng khi duyệt.", turn.Answer);
            var turnPath = Turn(conversation, turn);
            var feedback = await ReadAsync<AssistantTurnResponse>(owner.PutAsJsonAsync(turnPath + "/feedback", new AssistantFeedbackInput(1)));
            Assert.Equal(1, feedback.Vote);
            using var foreignStop = await other.PostAsync(turnPath + "/stop", null);
            Assert.Equal(HttpStatusCode.NotFound, foreignStop.StatusCode);
            using var mismatch = await owner.PostAsJsonAsync(Conversation(conversation) + "/turns", input with { Question = "Nội dung khác" });
            await ProblemAsync(mismatch, HttpStatusCode.Conflict, "assistant_request_conflict");
            Assert.Equal(turn.Id, (await AskAsync(owner, conversation, input)).Id);
            Assert.Equal(1, fake.Calls);

            grant = await ReadAsync<RoleAccess>(admin.PutAsJsonAsync(rolePath, new UpdateRoleRequest(original.Permissions, grant.Version)));
            var reloaded = (await owner.GetFromJsonAsync<AssistantDetail>(Conversation(conversation)))!;
            Assert.Equal(conversation.Title, reloaded.Conversation.Title);
            AssertHidden(Assert.Single(reloaded.Turns.Items));
            AssertHidden(await AskAsync(owner, conversation, input));
            AssertHidden((await owner.GetFromJsonAsync<AssistantTurnResponse>(Conversation(conversation) + $"/requests/{input.RequestId}"))!);
            using var vote = await owner.PutAsJsonAsync(turnPath + "/feedback", new AssistantFeedbackInput(-1));
            await ProblemAsync(vote, HttpStatusCode.Forbidden, "assistant_permissions_revoked");
            using var doc = await owner.GetAsync(Root + "/sources/" + SalesDoc);
            Assert.Equal(HttpStatusCode.NotFound, doc.StatusCode);
            Assert.Equal(1, fake.Calls);
        }
        finally
        {
            await ReadAsync<RoleAccess>(admin.PutAsJsonAsync(rolePath, new UpdateRoleRequest(original.Permissions, grant.Version)));
        }
    }

    [SqlServerFact]
    public async Task Quota_races_replay_one_dispatch_and_stop_cancels_without_late_overwrite()
    {
        await ClearAssistantAsync();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var sharedCancellation = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var late = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var fake = new FakeProvider((_, ct) =>
        {
            ct.Register(() => sharedCancellation.TrySetResult());
            started.TrySetResult();
            return late.Task;
        });
        await using var app = Server(fake, configure: x => { x.GlobalCallsPerDay = 1; x.UserCallsPerDay = 1; x.UserCallsPerMinute = 1; });
        using var admin = await LoginAsync(app);
        var conversation = await CreateAsync(admin);
        var competing = await CreateAsync(admin);
        var input = Ask();
        var running = AskAsync(admin, conversation, input);
        try
        {
            await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
            var replay = await AskAsync(admin, conversation, input);
            Assert.Equal("running", replay.Status);
            using var active = await admin.PostAsJsonAsync(Conversation(conversation) + "/turns", Ask());
            await ProblemAsync(active, HttpStatusCode.Conflict, "assistant_active");
            using var quota = await admin.PostAsJsonAsync(Conversation(competing) + "/turns", Ask());
            await ProblemAsync(quota, HttpStatusCode.TooManyRequests, "assistant_quota");
            var stopped = await ReadAsync<AssistantTurnResponse>(admin.PostAsync(Turn(conversation, replay) + "/stop", null));
            Assert.Equal("stopped", stopped.Status);
            await sharedCancellation.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal("stopped", (await running.WaitAsync(TimeSpan.FromSeconds(10))).Status);
            late.TrySetResult(Response());
            Assert.Null((await AskAsync(admin, conversation, input)).Answer);
            var saved = await StoredAsync(app, replay.Id);
            Assert.NotNull(saved.AttemptedAtUtc);
            Assert.True(saved.ReservedCostUsd > 0);
            Assert.Null(saved.ActualCostUsd);
            Assert.Equal(1, fake.Calls);
        }
        finally { late.TrySetResult(Response()); }
    }

    [SqlServerFact]
    public async Task Invalid_citations_and_usage_are_accounted_without_accepting_links_or_further_anomalous_calls()
    {
        await ClearAssistantAsync();
        var requests = 0;
        var fake = new FakeProvider((_, _) => Task.FromResult(Interlocked.Increment(ref requests) switch
        {
            1 => Response("workflow.invalid"),
            2 => Response(usage: false),
            _ => Response(promptTokens: 25_000)
        }));
        await using var app = Server(fake);
        using var admin = await LoginAsync(app);
        var conversation = await CreateAsync(admin);
        var invalid = await AskAsync(admin, conversation, Ask());
        Assert.Equal("invalid_provider_response", invalid.Outcome);
        Assert.Null(invalid.Answer);
        Assert.True((await StoredAsync(app, invalid.Id)).ActualCostUsd > 0);
        var missing = await AskAsync(admin, conversation, Ask());
        Assert.Equal("completed", missing.Status);
        var missed = await StoredAsync(app, missing.Id);
        Assert.Null(missed.ActualCostUsd);
        Assert.True(missed.ReservedCostUsd > 0);
        var anomalous = await AskAsync(admin, conversation, Ask());
        Assert.Equal("provider_usage_anomaly", anomalous.Outcome);
        var actual = await StoredAsync(app, anomalous.Id);
        Assert.True(actual.BudgetAnomaly);
        Assert.True(actual.ActualCostUsd > actual.ReservedCostUsd);
        using var denied = await admin.PostAsJsonAsync(Conversation(conversation) + "/turns", Ask());
        await ProblemAsync(denied, HttpStatusCode.TooManyRequests, "assistant_quota");
        Assert.Equal(3, fake.Calls);
    }

    [SqlServerFact]
    public async Task Extreme_reported_usage_preserves_the_budget_anomaly_when_amount_exceeds_sql_precision()
    {
        await ClearAssistantAsync();
        var fake = new FakeProvider((_, _) => Task.FromResult(Response(promptTokens: long.MaxValue)));
        await using var app = Server(fake, configure: x =>
        {
            x.InputUsdPerMillion = 10_000m;
            x.OutputUsdPerMillion = 10_000m;
            x.UserDailyBudgetUsd = 250m;
            x.GlobalDailyBudgetUsd = 500m;
        });
        using var admin = await LoginAsync(app);
        var conversation = await CreateAsync(admin);
        var input = Ask();
        var turn = await AskAsync(admin, conversation, input);
        Assert.Equal("failed", turn.Status);
        Assert.Equal("provider_usage_anomaly", turn.Outcome);
        var stored = await StoredAsync(app, turn.Id);
        Assert.True(stored.BudgetAnomaly);
        Assert.Null(stored.ActualCostUsd);
        Assert.True(stored.ReservedCostUsd > 0);
        Assert.Equal(turn.Id, (await AskAsync(admin, conversation, input)).Id);
        var another = await CreateAsync(admin);
        using var denied = await admin.PostAsJsonAsync(Conversation(another) + "/turns", Ask());
        await ProblemAsync(denied, HttpStatusCode.TooManyRequests, "assistant_quota");
        Assert.Equal(1, fake.Calls);
    }

    [SqlServerFact]
    public async Task Disabled_provider_still_limits_concurrent_conversation_creates_at_the_daily_ceiling()
    {
        var fake = new FakeProvider((_, _) => throw new InvalidOperationException("Provider must stay disabled."));
        await using var app = Server(fake, enabled: false);
        using var admin = await LoginAsync(app);
        var user = await UserAsync(admin, "Viewer");
        using var owner = await LoginAsync(app, user);
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
            var ownerId = await db.Users.Where(x => x.Email == user.Email).Select(x => x.Id).SingleAsync();
            var now = DateTime.UtcNow;
            db.AddRange(Enumerable.Range(0, 99).Select(_ => new AssistantConversation
            {
                OwnerId = ownerId, Mode = "knowledge", Title = "Tra cứu tài liệu", CreatedAtUtc = now
            }));
            await db.SaveChangesAsync();
        }
        var path = Root + "/conversations";
        var responses = await Task.WhenAll(
            owner.PostAsJsonAsync(path, new AssistantCreateInput("knowledge")),
            owner.PostAsJsonAsync(path, new AssistantCreateInput("inventory")));
        try
        {
            Assert.Single(responses, x => x.StatusCode == HttpStatusCode.Created);
            await ProblemAsync(Assert.Single(responses, x => x.StatusCode == HttpStatusCode.TooManyRequests),
                HttpStatusCode.TooManyRequests, "assistant_quota");
            Assert.Equal(100, (await owner.GetFromJsonAsync<Page<AssistantConversationRow>>(path))!.Total);
            Assert.Equal(0, fake.Calls);
        }
        finally { foreach (var response in responses) response.Dispose(); }
    }

    [SqlServerFact]
    public async Task Expired_dispatch_is_unknown_and_not_retried_even_if_handler_returns_success_late()
    {
        await ClearAssistantAsync();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var late = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var fake = new FakeProvider((_, _) => { entered.TrySetResult(); return late.Task; });
        await using var app = Server(fake);
        using var admin = await LoginAsync(app);
        var conversation = await CreateAsync(admin);
        var input = Ask();
        var pending = AskAsync(admin, conversation, input);
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
            var active = await AskAsync(admin, conversation, input);
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
                var elapsed = DateTime.UtcNow.AddSeconds(-1);
                await db.Set<AssistantTurn>().Where(x => x.Id == active.Id)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.DeadlineUtc, elapsed));
            }
            var unknown = await AskAsync(admin, conversation, input);
            Assert.Equal("unknown", unknown.Status);
            Assert.Equal("dispatch_unknown", unknown.Outcome);
            late.TrySetResult(Response());
            var finished = await pending.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal("unknown", finished.Status);
            Assert.Null(finished.Answer);
            Assert.Null((await StoredAsync(app, active.Id)).ActualCostUsd);
            Assert.Equal(1, fake.Calls);
        }
        finally { late.TrySetResult(Response()); }
    }

    [SqlServerFact]
    public async Task Reported_usage_stays_on_the_vietnam_admission_day_across_midnight()
    {
        await ClearAssistantAsync();
        var clock = new AdjustableClock(DateTimeOffset.UtcNow);
        var fake = new FakeProvider((_, _) => Task.FromResult(Response()));
        await using var app = Server(fake, configure: x => { x.UserCallsPerDay = 1; x.GlobalCallsPerDay = 1; x.UserCallsPerMinute = 1; }, clock: clock);
        using var admin = await LoginAsync(app);
        var day = MiniErp.Application.Reporting.BusinessCalendar.DateAt(clock.GetUtcNow().UtcDateTime);
        var midnight = MiniErp.Application.Reporting.BusinessCalendar.StartUtc(day);
        clock.Set(midnight.AddSeconds(-2));
        var conversation = await CreateAsync(admin);
        var old = await AskAsync(admin, conversation, Ask());
        clock.Set(midnight.AddMinutes(2));
        // Simulate a recorded dispatch timestamp just across midnight which retained yesterday's admission.
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
            await db.Set<AssistantTurn>().Where(x => x.Id == old.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.AttemptedAtUtc, midnight.AddSeconds(1)));
        }
        var next = await AskAsync(admin, conversation, Ask());
        Assert.Equal("completed", next.Status);
        Assert.Equal(2, fake.Calls);
        Assert.True((await StoredAsync(app, old.Id)).CreatedAtUtc < midnight);
        Assert.True((await StoredAsync(app, next.Id)).CreatedAtUtc >= midnight);
    }

    private sealed class AdjustableClock(DateTimeOffset value) : TimeProvider
    {
        private long _ticks = value.UtcTicks;
        public void Set(DateTime utc) => Interlocked.Exchange(ref _ticks, utc.Ticks);
        public override DateTimeOffset GetUtcNow() => new(Interlocked.Read(ref _ticks), TimeSpan.Zero);
    }

    private WebApplicationFactory<Program> Server(FakeProvider fake, bool enabled = true, Action<AssistantSettings>? configure = null,
        TimeProvider? clock = null) =>
        fixture.WithWebHostBuilder(web => web.ConfigureTestServices(services =>
        {
            if (clock is not null) services.AddSingleton(clock);
            services.PostConfigure<AssistantSettings>(x =>
            {
                x.Enabled = enabled;
                x.Endpoint = "https://fake.example.test/v1/chat/completions";
                x.ApiKey = "fake-test-key";
                x.Model = "fake-model";
                x.InputUsdPerMillion = 1;
                x.OutputUsdPerMillion = 1;
                x.UserDailyBudgetUsd = 1;
                x.GlobalDailyBudgetUsd = 5;
                x.UserCallsPerMinute = 10;
                configure?.Invoke(x);
            });
            services.AddHttpClient<AssistantProvider>().ConfigurePrimaryHttpMessageHandler(() => fake);
        }));

    private async Task ClearAssistantAsync()
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        // Scope test cleanup to synthetic Assistant users and admins' fake test question.
        var ids = db.Set<AssistantTurn>().Where(x => x.Question == Question &&
            (x.Conversation.OwnerId == db.Users.Where(u => u.Email == fixture.AdminEmail).Select(u => u.Id).Single() ||
                db.Users.Any(u => u.Id == x.Conversation.OwnerId && u.Email!.StartsWith("assistant-") && u.Email.EndsWith("@minierp.example"))));
        await ids.ExecuteDeleteAsync();
    }

    private static async Task<AssistantTurn> StoredAsync(WebApplicationFactory<Program> app, Guid id)
    {
        await using var scope = app.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ErpDbContext>().Set<AssistantTurn>().AsNoTracking().SingleAsync(x => x.Id == id);
    }

    private async Task<HttpClient> LoginAsync(WebApplicationFactory<Program> app, (string Email, string Password)? account = null)
    {
        var address = new IPAddress([127, 10, 0, checked((byte)Interlocked.Increment(ref _address))]);
        var client = new HttpClient(app.Server.CreateHandler(x => x.Connection.RemoteIpAddress = address)) { BaseAddress = new Uri(ErpFixture.Origin) };
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login")
            { Content = JsonContent.Create(new LoginRequest(account?.Email ?? fixture.AdminEmail, account?.Password ?? fixture.AdminPassword)) };
            request.Headers.Add("Origin", ErpFixture.Origin);
            request.Headers.Add("X-MiniErp-Session", "1");
            var session = await ReadAsync<MiniErp.Api.Auth.SessionResponse>(client.SendAsync(request));
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
            return client;
        }
        catch { client.Dispose(); throw; }
    }

    private static async Task<(string Email, string Password)> UserAsync(HttpClient admin, string role)
    {
        var email = $"assistant-{Guid.NewGuid():N}@minierp.example";
        var password = Guid.NewGuid().ToString("N") + "Aa7!";
        await ReadAsync<UserAccount>(admin.PostAsJsonAsync("/api/v1/users", new CreateUserRequest(email, "Assistant test", password, role)));
        return (email, password);
    }

    private static AssistantAskInput Ask() => new(Guid.NewGuid(), Question, SalesDoc);
    private static Task<AssistantConversationRow> CreateAsync(HttpClient client) =>
        ReadAsync<AssistantConversationRow>(client.PostAsJsonAsync(Root + "/conversations", new AssistantCreateInput("knowledge")));
    private static string Conversation(AssistantConversationRow x) => Root + $"/conversations/{x.Id}";
    private static string Turn(AssistantConversationRow conversation, AssistantTurnResponse turn) => Conversation(conversation) + $"/turns/{turn.Id}";
    private static Task<AssistantTurnResponse> AskAsync(HttpClient client, AssistantConversationRow conversation, AssistantAskInput input) =>
        ReadAsync<AssistantTurnResponse>(client.PostAsJsonAsync(Conversation(conversation) + "/turns", input));

    private static void AssertHidden(AssistantTurnResponse turn)
    {
        Assert.True(turn.Hidden);
        Assert.Null(turn.Question);
        Assert.Null(turn.Answer);
        Assert.Null(turn.CitationIds);
        Assert.Null(turn.Evidence);
        Assert.Null(turn.Vote);
    }

    private static HttpResponseMessage Response(string citation = SalesDoc, bool usage = true, long promptTokens = 100) =>
        new(HttpStatusCode.OK)
        {
            Content = JsonContent.Create(new
            {
                choices = new[] { new { message = new { content = JsonSerializer.Serialize(new { explanation = "Đơn bán giữ hàng khi duyệt.", citationIds = new[] { citation } }) } } },
                usage = usage ? new { prompt_tokens = promptTokens, completion_tokens = 20, total_tokens = (decimal)promptTokens + 20 } : null
            })
        };

    private static async Task<T> ReadAsync<T>(Task<HttpResponseMessage> pending)
    {
        using var response = await pending;
        Assert.True(response.IsSuccessStatusCode, $"HTTP {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task ProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal(code, (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
    }

    // Test-only transport. No provider credentials or network traffic.
    private sealed class FakeProvider(Func<string, CancellationToken, Task<HttpResponseMessage>> answer) : HttpMessageHandler
    {
        private int _calls;
        public int Calls => Volatile.Read(ref _calls);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _calls);
            Assert.Equal("fake.example.test", request.RequestUri!.Host);
            return await answer(await request.Content!.ReadAsStringAsync(cancellationToken), cancellationToken);
        }
    }
}
