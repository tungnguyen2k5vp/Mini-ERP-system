using Microsoft.AspNetCore.Authorization;
using MiniErp.Api.Auth;
using MiniErp.Application.Auth;
using MiniErp.Application.Catalog;
using MiniErp.Infrastructure.Catalog;

namespace MiniErp.Api.Catalog;

internal static class ProductUnitEndpoints
{
    public static void MapProductUnits(this RouteGroupBuilder api)
    {
        api.MapGet("/products/{id:guid}/units", async (Guid id, HttpContext http, IIdentityService identity, ProductUnitService service, CancellationToken ct) =>
        {
            var grants = (await identity.GetProfileAsync(http.User.AccountId()!.Value, ct))!.Permissions;
            return grants.Any(p => p is Permissions.ViewCatalog or Permissions.UpdateCatalog or Permissions.ViewInventory or Permissions.ViewSales or Permissions.CreateSales or Permissions.ViewPurchasing or Permissions.CreatePurchasing or Permissions.ManagePricing)
                ? Results.Ok(await service.ListAsync(id, ct)) : Results.Forbid();
        }).Produces<ProductUnitChoice[]>();
        api.MapPut("/products/{id:guid}/units/{unitId:guid}", async (Guid id, Guid unitId, ProductUnitInput input, HttpContext http, ProductUnitService service, CancellationToken ct) =>
            Results.Ok(await service.SaveAsync(id, unitId, input, http.Actor(), ct))).RequireAuthorization(Permissions.UpdateCatalog);
    }
}
