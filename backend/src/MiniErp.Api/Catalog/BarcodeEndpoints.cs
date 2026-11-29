using MiniErp.Api.Auth;
using MiniErp.Application.Auth;
using MiniErp.Application.Catalog;
using MiniErp.Domain;
using MiniErp.Infrastructure.Catalog;

namespace MiniErp.Api.Catalog;

internal static class BarcodeEndpoints
{
    public static void MapBarcodes(this RouteGroupBuilder api)
    {
        var bars = api.MapGroup("/products/{productId:guid}/barcodes").WithTags("Barcodes");
        bars.MapGet("/", async (Guid productId, HttpContext http, IIdentityService identity, BarcodeService service, CancellationToken ct) =>
        {
            var grants = (await identity.GetProfileAsync(http.User.AccountId()!.Value, ct))?.Permissions ?? [];
            return grants.Any(p => p is Permissions.ViewCatalog or Permissions.UpdateCatalog)
                ? Results.Ok(await service.ListAsync(productId, ct)) : Results.Forbid();
        }).Produces<BarcodeRow[]>().WithName("ListProductBarcodes");
        bars.MapPut("/", async (Guid productId, BarcodeInput input, HttpContext http, BarcodeService service, CancellationToken ct) =>
            TypedResults.Ok(await service.SaveAsync(productId, input, http.Actor(), ct)))
            .RequireAuthorization(Permissions.UpdateCatalog).ProducesProblem(409).WithName("SaveProductBarcode");
        api.MapPost("/barcodes/scan", async (BarcodeScanInput input, HttpContext http, IIdentityService identity, BarcodeService service, CancellationToken ct) =>
        {
            var grants = (await identity.GetProfileAsync(http.User.AccountId()!.Value, ct))?.Permissions ?? [];
            var authorized = input.Context switch
            {
                "catalog" => grants.Any(p => p is Permissions.ViewCatalog or Permissions.UpdateCatalog),
                "inventory" => grants.Contains(Permissions.ViewInventory),
                "purchase" => grants.Any(p => p is Permissions.ViewPurchasing or Permissions.CreatePurchasing),
                "sales" => grants.Any(p => p is Permissions.ViewSales or Permissions.CreateSales),
                _ => throw ErpException.Invalid("invalid_barcode_context", "Ngữ cảnh quét mã không hợp lệ.")
            };
            return authorized ? Results.Ok(await service.ScanAsync(input.Code, ct)) : Results.Forbid();
        }).WithTags("Barcodes").Produces<BarcodeScanResult>().ProducesProblem(409).WithName("ScanProductBarcode");
    }
}
