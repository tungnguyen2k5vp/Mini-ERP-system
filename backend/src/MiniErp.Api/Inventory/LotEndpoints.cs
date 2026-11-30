using Microsoft.AspNetCore.Authorization;
using MiniErp.Api.Auth;
using MiniErp.Application.Auth;
using MiniErp.Infrastructure.Inventory;

namespace MiniErp.Api.Inventory;

internal static class LotEndpoints
{
    public static void MapLots(this RouteGroupBuilder api)
    {
        var lots = api.MapGroup("/inventory/lots").WithTags("Inventory").RequireAuthorization(Permissions.ViewInventory);
        lots.MapGet("", async (Guid? lotId, Guid? warehouseId, Guid? productId, string? search, string? expiryState, DateOnly? untilDate,
            bool? positiveOnly, int? page, int? pageSize, LotService service, CancellationToken ct) =>
        {
            var (number, size) = ApiPaging.Validate(page, pageSize, search);
            return TypedResults.Ok(await service.ListAsync(lotId, warehouseId, productId, search, expiryState, untilDate, positiveOnly ?? true, number, size, ct));
        }).WithName("ListInventoryLots").ProducesProblem(400);
        lots.MapGet("/{lotId:guid}/movements", async (Guid lotId, Guid? warehouseId, int? page, int? pageSize, LotService service, CancellationToken ct) =>
        {
            var (number, size) = ApiPaging.Validate(page, pageSize);
            return TypedResults.Ok(await service.MovementsAsync(lotId, warehouseId, number, size, ct));
        }).WithName("ListInventoryLotMovements").ProducesProblem(404);

        var tracking = api.MapGroup("/inventory/lot-tracking/{productId:guid}").WithTags("Inventory");
        tracking.MapGet("", async (Guid productId, LotService service, CancellationToken ct) =>
            TypedResults.Ok(await service.StatusAsync(productId, ct)))
            .RequireAuthorization(policy => policy.RequireAssertion(async context =>
            {
                if (context.User.AccountId() is not { } id || context.Resource is not HttpContext http) return false;
                var profile = await http.RequestServices.GetRequiredService<IIdentityService>().GetProfileAsync(id, http.RequestAborted);
                return profile?.Permissions.Any(x => x is Permissions.ViewInventory or Permissions.PostInventory) == true;
            }))
            .WithName("GetInventoryLotTracking").ProducesProblem(404);
        tracking.MapPut("", async (Guid productId, HttpContext http, LotService service, CancellationToken ct) =>
            TypedResults.Ok(await service.EnableAsync(productId, http.Actor(), ct)))
            .RequireAuthorization(Permissions.UpdateCatalog, Permissions.PostInventory)
            .WithName("EnableInventoryLotTracking").ProducesProblem(404).ProducesProblem(409);
    }
}
