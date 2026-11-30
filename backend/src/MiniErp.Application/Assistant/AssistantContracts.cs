using System.Text.Json.Serialization;
using MiniErp.Application;

namespace MiniErp.Application.Assistant;

public sealed record AssistantAvailability(bool Enabled, bool Configured, string[] Modes);
public sealed record AssistantCreateInput(string Mode);
public sealed record AssistantAskInput(Guid RequestId, string Question, string? Intent = null,
    DateOnly? From = null, DateOnly? To = null, Guid? WarehouseId = null, Guid? ProductId = null, Guid? PartnerId = null);
public sealed record AssistantFeedbackInput([property: JsonRequired] int? Vote);
public sealed record AssistantConversationRow(Guid Id, string Mode, string Title, DateTime CreatedAtUtc);
public sealed record AssistantDetail(AssistantConversationRow Conversation, Page<AssistantTurnResponse> Turns);
public sealed record AssistantTurnResponse(Guid Id, Guid RequestId, string Status, string? Outcome, DateTime CreatedAtUtc,
    DateTime? CompletedAtUtc, bool Hidden, string? Question, string? Answer, string[]? CitationIds, AssistantEvidenceResponse? Evidence, int? Vote);

public sealed record AssistantColumn(string Key, string Label, string Unit);
public sealed record AssistantEvidenceRow(string Label, Dictionary<string, decimal?> Values);
public sealed record AssistantSource(string Id, string Title, string Kind, string? Href, string? Excerpt = null, string? Version = null);
public sealed record AssistantEvidenceResponse(string Title, DateOnly? From, DateOnly? To, DateTime? AsOfUtc, string[] Assumptions,
    AssistantColumn[] Columns, AssistantEvidenceRow[] Rows, AssistantSource[] Sources,
    [property: JsonIgnore] string[] RequiredGrants, [property: JsonIgnore] bool Sufficient = true);

public interface IAssistantEvidence
{
    Task<AssistantEvidenceResponse> BuildAsync(string mode, AssistantAskInput input, IReadOnlySet<string> grants, CancellationToken ct);
    Task<AssistantSource> SourceAsync(string id, IReadOnlySet<string> grants, CancellationToken ct);
    Task<AssistantSource[]> SourcesAsync(IReadOnlySet<string> grants, CancellationToken ct);
}
