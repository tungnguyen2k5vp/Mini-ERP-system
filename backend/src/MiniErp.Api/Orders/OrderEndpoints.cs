using Microsoft.AspNetCore.Authorization;
using MiniErp.Api.Auth;
using MiniErp.Application.Auth;
using MiniErp.Application.Orders;
using MiniErp.Domain;
using MiniErp.Domain.Orders;
using MiniErp.Infrastructure.Orders;
using MiniErp.Infrastructure.Catalog;
using MiniErp.Application.Catalog;
using MiniErp.Application;
namespace MiniErp.Api.Orders;
internal static class OrderEndpoints
{
    public static void MapOrders(this RouteGroupBuilder api)
    {
        var orders = api.MapGroup("/orders").WithTags("Orders").AddEndpointFilter<FinancialFields>();
        orders.MapGet("/options",async (OrderKind kind,bool? includeProducts,HttpContext http,IAuthorizationService auth,OrderService service,CancellationToken ct)=>
        {
            if (!Enum.IsDefined(kind)) throw ErpException.Invalid("invalid_order_kind","Loại đơn không hợp lệ.");
            var prefix=kind==OrderKind.Purchase?"Purchasing.":"Sales.";
            if (!(await auth.AuthorizeAsync(http.User,http,prefix+"View")).Succeeded && !(await auth.AuthorizeAsync(http.User,http,prefix+"Create")).Succeeded &&
                !(kind == OrderKind.Sales && (await auth.AuthorizeAsync(http.User,http,Permissions.ManagePricing)).Succeeded))
                return Results.Forbid();
            if (includeProducts != false) http.Response.Headers["Deprecation"] = "true";
            return Results.Ok(await service.OptionsAsync(kind,ct,includeProducts != false));
        });
        orders.MapGet("/product-search",async (OrderKind kind,string? search,Guid? categoryId,Guid? includedId,int? page,int? pageSize,HttpContext http,IAuthorizationService auth,CatalogService catalog,CancellationToken ct)=>
        {
            if (!Enum.IsDefined(kind)) throw ErpException.Invalid("invalid_order_kind","Loại đơn không hợp lệ.");
            var prefix = kind == OrderKind.Purchase ? "Purchasing." : "Sales.";
            if (!(await auth.AuthorizeAsync(http.User,http,prefix+"View")).Succeeded && !(await auth.AuthorizeAsync(http.User,http,prefix+"Create")).Succeeded &&
                !(kind == OrderKind.Sales && (await auth.AuthorizeAsync(http.User,http,Permissions.ManagePricing)).Succeeded))
                return Results.Forbid();
            var (number,size) = ApiPaging.Validate(page,pageSize,search);
            if (size > 50) throw ErpException.Invalid("invalid_paging","Chỉ tìm tối đa 50 sản phẩm mỗi trang.");
            return Results.Ok(await catalog.ProductChoicesAsync(search,categoryId,includedId,number,size,ct));
        }).Produces<Page<ProductChoice>>().WithName("SearchOrderProducts");
        orders.MapGet("/",async (OrderKind kind,Guid? partnerId,int? page,int? pageSize,string? search,OrderStatus? status,string? sort,bool? descending,bool? onlyOverdue,HttpContext http,IAuthorizationService auth,IIdentityService identity,OrderService service,CancellationToken ct) =>
        {
            await RequireAsync(http,auth,kind,"View");
            var (number,size) = ApiPaging.Validate(page,pageSize,search);
            if (status.HasValue && !Enum.IsDefined(status.Value) || sort is not (null or "number" or "createdAtUtc" or "total" or "status"))
                throw ErpException.Invalid("invalid_order_filter","Bộ lọc hoặc cột sắp xếp không hợp lệ.");
            if (kind == OrderKind.Purchase && sort == "total" &&
                !FinancialFields.PurchasePrices((await identity.GetProfileAsync(http.User.AccountId()!.Value,ct))?.Permissions ?? []))
                return Results.Forbid();
            return Results.Ok(await service.ListAsync(kind,partnerId,number,size,ct,search,status,sort,descending??true,onlyOverdue??false));
        });
        orders.MapGet("/{id:int}",async (int id,HttpContext http,IAuthorizationService auth,IIdentityService identity,OrderService service,CancellationToken ct) =>
        {
            await RequireAsync(http,auth,await service.KindAsync(id,ct),"View", target: true);
            var detail = await service.DetailAsync(id,ct);
            return Results.Ok(detail with { CanApprove = CanApprove(detail,http,await GrantsAsync(http,identity),service) });
        });
        orders.MapGet("/{id:int}/credit-exposure",async (int id,HttpContext http,IAuthorizationService auth,IIdentityService identity,OrderService service,CancellationToken ct) =>
        {
            var grants = await GrantsAsync(http,identity);
            if (!grants.Contains(Permissions.ApproveSales) && !(grants.Contains(Permissions.ViewFinance) && grants.Contains(Permissions.ViewSales)))
                return Results.Forbid();
            var kind = await service.KindAsync(id,ct);
            if (kind == OrderKind.Purchase)
                await RequireAsync(http,auth,kind,"View",target: true);
            return Results.Ok(await service.CreditExposureAsync(id,ct));
        });
        orders.MapPost("/",async (OrderInput input,HttpContext http,IAuthorizationService auth,IIdentityService identity,OrderService service,CancellationToken ct) =>
        {
            await RequireAsync(http,auth,input.Kind,"Create");
            var result = await service.CreateAsync(input,http.Actor(),ct);
            result = result with { CanApprove = CanApprove(result,http,await GrantsAsync(http,identity),service) };
            return Results.Created($"/api/v1/orders/{result.Order.Id}",result);
        });
        orders.MapPut("/{id:int}",async (int id,OrderEditInput input,HttpContext http,IAuthorizationService auth,OrderService service,CancellationToken ct) =>
        {
            await RequireAsync(http,auth,await service.KindAsync(id,ct),"Create",target: true);
            return Results.Ok(await service.EditAsync(id,input,http.Actor(),ct));
        });
        foreach (var action in new[] { "submit","approve","cancel","reject","return-for-revision" })
        {
            orders.MapPost("/{id:int}/"+action,async (int id,OrderVersion input,HttpContext http,IAuthorizationService auth,IIdentityService identity,OrderService service,CancellationToken ct) =>
            {
                await RequireAsync(http,auth,await service.KindAsync(id,ct),action is "approve" or "reject" or "return-for-revision" ? "Approve" : action == "cancel" ? "Cancel" : "Create",target: true);
                var grants = await GrantsAsync(http,identity);
                var self = grants.Contains(Permissions.SelfApproveOrders);
                var above = grants.Contains(Permissions.ApproveOrdersAboveLimit);
                var detail = await service.TransitionAsync(id,action,input,http.Actor(),ct,self,above,grants.Contains(Permissions.OverrideCreditLimit));
                return Results.Ok(detail with { CanApprove = CanApprove(detail,http,grants,service) });
            });
        }
        orders.MapPost("/{id:int}/fulfill",async (int id,FulfillmentInput input,HttpContext http,IAuthorizationService auth,OrderService service,CancellationToken ct) =>
        {
            await RequireAsync(http,auth,await service.KindAsync(id,ct),"View",target: true);
            return Results.Ok(await service.FulfillAsync(id,input,http.Actor(),ct));
        }).RequireAuthorization(Permissions.PostInventory);
        orders.MapPost("/{id:int}/fulfillments/{fulfillmentId:int}/reverse",async (int id,int fulfillmentId,HttpContext http,IAuthorizationService auth,OrderService service,CancellationToken ct) =>
        {
            await RequireAsync(http,auth,await service.KindAsync(id,ct),"View",target: true);
            return Results.Ok(await service.ReverseAsync(id,fulfillmentId,http.Actor(),ct));
        }).RequireAuthorization(Permissions.PostInventory);
    }
    private static async Task<string[]> GrantsAsync(HttpContext http,IIdentityService identity) =>
        (await identity.GetProfileAsync(http.User.AccountId()!.Value,http.RequestAborted))?.Permissions ?? [];
    private static bool CanApprove(OrderDetail detail,HttpContext http,string[] grants,OrderService service)
    {
        var grant = detail.Order.Kind == OrderKind.Purchase ? Permissions.ApprovePurchasing : Permissions.ApproveSales;
        return grants.Contains(grant) && service.CanApprove(detail,http.Actor().UserId,
            grants.Contains(Permissions.SelfApproveOrders),grants.Contains(Permissions.ApproveOrdersAboveLimit));
    }
    private static async Task RequireAsync(HttpContext http,IAuthorizationService auth,OrderKind kind,string action,bool target = false)
    {
        if (!Enum.IsDefined(kind)) throw ErpException.Invalid("invalid_order_kind", "Loại đơn không hợp lệ.");
        var module = kind == OrderKind.Purchase ? "Purchasing." : "Sales.";
        if ((await auth.AuthorizeAsync(http.User,http,module+action)).Succeeded) return;
        if (target && (action == "View" || !(await auth.AuthorizeAsync(http.User,http,module+"View")).Succeeded))
            throw ErpException.Missing("order_missing", "Không tìm thấy đơn.");
        throw new BadHttpRequestException("Forbidden",403);
    }
}
