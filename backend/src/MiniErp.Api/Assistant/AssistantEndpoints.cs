using MiniErp.Api.Auth;
using MiniErp.Application.Assistant;
using MiniErp.Infrastructure.Assistant;

namespace MiniErp.Api.Assistant;

internal static class AssistantEndpoints
{
    public static void MapAssistant(this RouteGroupBuilder api)
    {
        var assistant = api.MapGroup("/assistant").WithTags("Assistant").RequireRateLimiting("assistant")
            .AddEndpointFilter(async (context, next) =>
            {
                context.HttpContext.Response.Headers.CacheControl = "no-store";
                return await next(context);
            });
        assistant.MapGet("/status", (AssistantService service) => TypedResults.Ok(service.Status()))
            .WithName("GetAssistantStatus");
        assistant.MapGet("/knowledge", async (HttpContext http, AssistantService service, CancellationToken ct) =>
            TypedResults.Ok(await service.KnowledgeAsync(Owner(http), ct))).WithName("ListAssistantKnowledge");
        assistant.MapGet("/knowledge/{docId}/{sectionId}", async (string docId, string sectionId, HttpContext http, AssistantService service, CancellationToken ct) =>
            TypedResults.Ok(await service.SourceAsync(Owner(http), docId + "." + sectionId, ct))).WithName("GetAssistantKnowledge").ProducesProblem(404);
        assistant.MapGet("/sources/{sourceId}", async (string sourceId, HttpContext http, AssistantService service, CancellationToken ct) =>
            TypedResults.Ok(await service.SourceAsync(Owner(http), sourceId, ct))).WithName("GetAssistantSource").ProducesProblem(404);
        var conversations = assistant.MapGroup("/conversations");
        conversations.MapPost("", async (AssistantCreateInput input, HttpContext http, AssistantService service, CancellationToken ct) =>
        {
            var conversation = await service.CreateAsync(Owner(http), input, ct);
            return TypedResults.Created($"/api/v1/assistant/conversations/{conversation.Id:D}", conversation);
        }).WithName("CreateAssistantConversation").ProducesProblem(400).ProducesProblem(429);
        conversations.MapGet("", async (int? page, int? pageSize, HttpContext http, AssistantService service, CancellationToken ct) =>
        {
            var (number, size) = ApiPaging.Validate(page, pageSize);
            return TypedResults.Ok(await service.ListAsync(Owner(http), number, size, ct));
        }).WithName("ListAssistantConversations");
        conversations.MapGet("/{id:guid}", async (Guid id, int? page, int? pageSize, HttpContext http, AssistantService service, CancellationToken ct) =>
        {
            var (number, size) = ApiPaging.Validate(page, pageSize);
            return TypedResults.Ok(await service.DetailAsync(Owner(http), id, number, size, ct));
        }).WithName("GetAssistantConversation").ProducesProblem(404);
        conversations.MapGet("/{id:guid}/turns/{turnId:guid}", async (Guid id, Guid turnId, HttpContext http, AssistantService service, CancellationToken ct) =>
            TypedResults.Ok(await service.GetAsync(Owner(http), id, turnId, ct))).WithName("GetAssistantTurn").ProducesProblem(404);
        conversations.MapGet("/{id:guid}/requests/{requestId:guid}", async (Guid id, Guid requestId, HttpContext http, AssistantService service, CancellationToken ct) =>
            TypedResults.Ok(await service.GetAsync(Owner(http), id, requestId, ct, byRequest: true))).WithName("GetAssistantRequest").ProducesProblem(404);
        conversations.MapPost("/{id:guid}/turns", async (Guid id, AssistantAskInput input, HttpContext http, AssistantService service, CancellationToken ct) =>
            TypedResults.Ok(await service.AskAsync(Owner(http), id, input, ct))).WithName("AskAssistant")
            .ProducesProblem(400).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409).ProducesProblem(429);
        conversations.MapPost("/{id:guid}/turns/{turnId:guid}/stop", async (Guid id, Guid turnId, HttpContext http, AssistantService service, CancellationToken ct) =>
            TypedResults.Ok(await service.StopAsync(Owner(http), id, turnId, ct))).WithName("StopAssistantTurn").ProducesProblem(404);
        conversations.MapPut("/{id:guid}/turns/{turnId:guid}/feedback", async (Guid id, Guid turnId, AssistantFeedbackInput input,
            HttpContext http, AssistantService service, CancellationToken ct) =>
            TypedResults.Ok(await service.FeedbackAsync(Owner(http), id, turnId, input, ct))).WithName("FeedbackAssistantTurn")
            .ProducesProblem(400).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409);
    }

    private static Guid Owner(HttpContext http) => http.User.AccountId()!.Value;
}
