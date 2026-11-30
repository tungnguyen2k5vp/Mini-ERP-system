using MiniErp.Application;
using System.Text.Json;

namespace MiniErp.Infrastructure.Persistence;

public sealed class AuditEntry
{
    public long Id { get; set; }
    public Guid? UserId { get; set; }
    public DateTime TimestampUtc { get; set; }
    public string Action { get; set; } = "";
    public string Entity { get; set; } = "";
    public string? EntityId { get; set; }
    public string CorrelationId { get; set; } = "";
    public string Result { get; set; } = "";
    public string? Before { get; set; }
    public string? After { get; set; }
    public string? Reason { get; set; }
    public string? InputVersion { get; set; }
    public string? ChangedFields { get; set; }
    public string? RequestId { get; set; }

    public static AuditEntry Create(RequestActor actor, DateTime utc, string action, string entity,
        string? entityId, string result = "Succeeded", string? before = null, string? after = null,
        string? reason = null, string? inputVersion = null) =>
        new()
        {
            UserId = actor.UserId, TimestampUtc = utc, Action = action, Entity = entity, EntityId = entityId,
            CorrelationId = actor.CorrelationId, Result = result, Before = before, After = after,
            Reason = reason, InputVersion = inputVersion, RequestId = actor.CorrelationId
        };

    public static AuditEntry Change(RequestActor actor, DateTime utc, string action, string entity,
        string entityId, object? before, object after, string? reason = null, string? inputVersion = null)
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var oldValue = before is null ? (JsonElement?)null : JsonSerializer.SerializeToElement(before, options);
        var newValue = JsonSerializer.SerializeToElement(after, options);
        var fields = newValue.EnumerateObject().Where(field => oldValue is null ||
            !oldValue.Value.TryGetProperty(field.Name, out var old) || !JsonElement.DeepEquals(old, field.Value))
            .Select(field => field.Name).ToArray();
        var entry = Create(actor, utc, action, entity, entityId, before: oldValue?.GetRawText(),
            after: newValue.GetRawText(), reason: reason, inputVersion: inputVersion);
        entry.ChangedFields = JsonSerializer.Serialize(fields);
        return entry;
    }
}
