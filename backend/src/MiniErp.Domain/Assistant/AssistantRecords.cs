namespace MiniErp.Domain.Assistant;

public enum AssistantStatus : byte { Pending = 1, Running = 2, Completed = 3, Stopped = 4, Failed = 5, Unknown = 6 }

public sealed class AssistantConversation
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid OwnerId { get; init; }
    public string Mode { get; init; } = "";
    public string Title { get; init; } = "";
    public DateTime CreatedAtUtc { get; init; }
}

public sealed class AssistantTurn
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid ConversationId { get; init; }
    public AssistantConversation Conversation { get; init; } = null!;
    public Guid RequestId { get; init; }
    public string PayloadHash { get; init; } = "";
    public string Question { get; init; } = "";
    public DateTime CreatedAtUtc { get; init; }
    public DateTime DeadlineUtc { get; set; }
    public DateTime? AttemptedAtUtc { get; set; }
    public DateTime? CompletedAtUtc { get; set; }
    public AssistantStatus Status { get; set; } = AssistantStatus.Pending;
    public string? Outcome { get; set; }
    public string RequiredGrantsJson { get; set; } = "[]";
    public string? EvidenceJson { get; set; }
    public string? Answer { get; set; }
    public string? CitationIdsJson { get; set; }
    public decimal ReservedCostUsd { get; set; }
    public decimal? ActualCostUsd { get; set; }
    public bool BudgetAnomaly { get; set; }
    public int? Vote { get; set; }
}
