using MiniErp.Api.Auth;
using MiniErp.Application.Auth;
using MiniErp.Application.Inventory;
using MiniErp.Infrastructure.Inventory;

namespace MiniErp.Api.Inventory;

internal static class PlanningEndpoints
{
    public static void MapPlanning(this RouteGroupBuilder api)
    {
        var planning = api.MapGroup("/inventory/planning").WithTags("Inventory").RequireAuthorization(Permissions.ViewInventory);
        planning.MapGet("", async (Guid? warehouseId, Guid? productId, Guid? categoryId, Guid? supplierId, string? search,
            DateOnly? untilDate, bool? onlyShortage, string? severity, int? page, int? pageSize, PlanningService service, CancellationToken ct) =>
        {
            var (number, size) = ApiPaging.Validate(page, pageSize, search);
            return TypedResults.Ok(await service.ListAsync(warehouseId, productId, categoryId, supplierId, search, untilDate,
                onlyShortage ?? false, severity, number, size, ct));
        }).WithName("ListInventoryPlanning").ProducesProblem(400);
        planning.MapGet("/options", async (PlanningService service, CancellationToken ct) =>
            TypedResults.Ok(await service.OptionsAsync(ct))).WithName("GetInventoryPlanningOptions");
        planning.MapGet("/{warehouseId:guid}/{productId:guid}", async (Guid warehouseId, Guid productId, DateOnly? untilDate,
            int? sourcePage, int? sourcePageSize, PlanningService service, CancellationToken ct) =>
        {
            var (number, size) = ApiPaging.Validate(sourcePage, sourcePageSize ?? 20);
            return TypedResults.Ok(await service.DetailAsync(warehouseId, productId, untilDate, number, size, ct));
        }).WithName("GetInventoryPlanning").ProducesProblem(400).ProducesProblem(404);
        planning.MapPut("/{warehouseId:guid}/{productId:guid}/policy", async (Guid warehouseId, Guid productId, PlanningPolicyInput input,
            HttpContext http, PlanningService service, CancellationToken ct) =>
            TypedResults.Ok(await service.SavePolicyAsync(warehouseId, productId, input, http.Actor(), ct)))
            .RequireAuthorization(Permissions.PlanInventory).WithName("SaveInventoryPlanningPolicy").ProducesProblem(400).ProducesProblem(409);
        planning.MapPost("/purchase-drafts", async (PlanningDraftInput input, HttpContext http, PlanningService service, CancellationToken ct) =>
            TypedResults.Ok(await service.CreateDraftsAsync(input, http.Actor(), ct)))
            .RequireAuthorization(Permissions.PlanInventory, Permissions.CreatePurchasing)
            .WithName("CreateInventoryPlanningDrafts").ProducesProblem(400).ProducesProblem(409);
    }
}
