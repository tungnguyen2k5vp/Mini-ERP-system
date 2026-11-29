using MiniErp.Api.Auth;
using MiniErp.Application;
using MiniErp.Application.Auth;
using MiniErp.Application.Orders;
using MiniErp.Infrastructure.Orders;

namespace MiniErp.Api.Orders;

internal static class PricingEndpoints
{
    public static void MapPricing(this RouteGroupBuilder api)
    {
        var pricing = api.MapGroup("/pricing").WithTags("Pricing");
        var lists = pricing.MapGroup("/price-lists");
        lists.MapGet("/", async (string? search, int? page, int? pageSize, PricingService service, CancellationToken ct) =>
        {
            var (number, size) = ApiPaging.Validate(page, pageSize, search);
            return TypedResults.Ok(await service.ListAsync(search, number, size, ct));
        }).WithName("ListPriceLists").RequireAny(Permissions.ViewSales, Permissions.ManagePricing);
        lists.MapGet("/{id:guid}", async (Guid id, PricingService service, CancellationToken ct) =>
            TypedResults.Ok(await service.DetailAsync(id, ct)))
            .WithName("GetPriceList").RequireAny(Permissions.ViewSales, Permissions.ManagePricing);
        lists.MapPost("/", async (PriceListInput input, HttpContext http, PricingService service, CancellationToken ct) =>
        {
            var result = await service.SaveAsync(null, input, http.Actor(), ct);
            return TypedResults.Created($"/api/v1/pricing/price-lists/{result.PriceList.Id}", result);
        }).RequireAuthorization(Permissions.ManagePricing).ProducesProblem(400).ProducesProblem(409).WithName("CreatePriceList");
        lists.MapPut("/{id:guid}", async (Guid id, PriceListInput input, HttpContext http, PricingService service, CancellationToken ct) =>
            TypedResults.Ok(await service.SaveAsync(id, input, http.Actor(), ct)))
            .RequireAuthorization(Permissions.ManagePricing).ProducesProblem(400).ProducesProblem(409).WithName("UpdatePriceList");

        var groups = pricing.MapGroup("/groups");
        groups.MapGet("/", async (string? search, int? page, int? pageSize, Guid? includedId, PricingService service, CancellationToken ct) =>
        {
            var (number, size) = ApiPaging.Validate(page, pageSize, search);
            return TypedResults.Ok(await service.ListGroupsAsync(search, number, size, ct, includedId));
        }).WithName("ListCustomerGroups").RequireAny(Permissions.ViewSales, Permissions.ManagePricing);
        groups.MapGet("/{id:guid}", async (Guid id, PricingService service, CancellationToken ct) =>
            TypedResults.Ok(await service.GroupDetailAsync(id, ct)))
            .RequireAuthorization(Permissions.ManagePricing).ProducesProblem(404).WithName("GetCustomerGroup");
        groups.MapPost("/", async (CustomerGroupInput input, HttpContext http, PricingService service, CancellationToken ct) =>
        {
            var result = await service.SaveGroupAsync(null, input, http.Actor(), ct);
            return TypedResults.Created($"/api/v1/pricing/groups/{result.Group.Id}", result);
        }).RequireAuthorization(Permissions.ManagePricing).ProducesProblem(400).ProducesProblem(409).WithName("CreateCustomerGroup");
        groups.MapPut("/{id:guid}", async (Guid id, CustomerGroupInput input, HttpContext http, PricingService service, CancellationToken ct) =>
            TypedResults.Ok(await service.SaveGroupAsync(id, input, http.Actor(), ct)))
            .RequireAuthorization(Permissions.ManagePricing).ProducesProblem(400).ProducesProblem(409).WithName("UpdateCustomerGroup");

        pricing.MapPost("/resolve", async (PriceResolveInput input, PricingService service, CancellationToken ct) =>
            TypedResults.Ok(await service.PreviewResolveAsync(input, ct)))
            .ProducesProblem(400).WithName("ResolvePrices").RequireAny(Permissions.ViewSales, Permissions.CreateSales);
    }

    private static void RequireAny(this RouteHandlerBuilder route, string first, string second) =>
        route.RequireAuthorization(policy => policy.RequireAssertion(async context =>
        {
            if (context.User.AccountId() is not { } accountId || context.Resource is not HttpContext http) return false;
            var profile = await http.RequestServices.GetRequiredService<IIdentityService>().GetProfileAsync(accountId, http.RequestAborted);
            return profile?.Permissions.Any(permission => permission == first || permission == second) == true;
        }));
}
