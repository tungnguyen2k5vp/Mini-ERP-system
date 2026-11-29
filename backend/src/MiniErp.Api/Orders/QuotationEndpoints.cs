using MiniErp.Api.Auth;
using MiniErp.Application;
using MiniErp.Application.Auth;
using MiniErp.Application.Orders;
using MiniErp.Infrastructure.Orders;
using MiniErp.Domain;
using MiniErp.Domain.Orders;

namespace MiniErp.Api.Orders;

internal static class QuotationEndpoints
{
    public static void MapQuotations(this RouteGroupBuilder api)
    {
        var quotes = api.MapGroup("/quotations").WithTags("Quotations");
        quotes.MapPost("/preview", async Task<IResult> (QuotationPreviewInput input, HttpContext http, IIdentityService identity, QuotationService service, CancellationToken ct) =>
        {
            var grants = (await identity.GetProfileAsync(http.User.AccountId()!.Value, ct))!.Permissions;
            if (input.QuotationId is not null && !grants.Contains(Permissions.ViewSales)) return Results.Forbid();
            return Results.Ok(await service.PreviewAsync(input, grants.Contains(Permissions.OverrideQuotationPrice), ct));
        }).RequireAuthorization(Permissions.CreateSales).Produces<QuotationPreview>();
        quotes.MapGet("/", async (string? search, int? page, int? pageSize, QuotationService service, CancellationToken ct) =>
        {
            var (number, size) = ApiPaging.Validate(page, pageSize, search);
            return Results.Ok(await service.ListAsync(search, number, size, ct));
        }).RequireAuthorization(Permissions.ViewSales).Produces<Page<QuotationRow>>();
        quotes.MapGet("/{id:int}", async (int id, QuotationService service, CancellationToken ct) =>
            Results.Ok(await service.DetailAsync(id, ct))).RequireAuthorization(Permissions.ViewSales).Produces<QuotationDetail>();
        quotes.MapPost("/", async (QuotationInput input, HttpContext http, IIdentityService identity, QuotationService service, CancellationToken ct) =>
        {
            var profile = await identity.GetProfileAsync(http.User.AccountId()!.Value, ct);
            var result = await service.SaveAsync(null, input, http.Actor(), profile!.Permissions.Contains(Permissions.OverrideQuotationPrice), ct);
            return Results.Created($"/api/v1/quotations/{result.Quotation.Id}", result);
        }).RequireAuthorization(Permissions.CreateSales).Produces<QuotationDetail>(201);
        quotes.MapPut("/{id:int}", async (int id, QuotationInput input, HttpContext http, IIdentityService identity, QuotationService service, CancellationToken ct) =>
        {
            var profile = await identity.GetProfileAsync(http.User.AccountId()!.Value, ct);
            return Results.Ok(await service.SaveAsync(id, input, http.Actor(), profile!.Permissions.Contains(Permissions.OverrideQuotationPrice), ct));
        }).RequireAuthorization(Permissions.CreateSales).Produces<QuotationDetail>();
        foreach (var action in new[] { "submit", "approve", "reject", "request-revision", "mark-sent", "accept", "cancel" })
        {
            var grant = action is "approve" or "reject" or "request-revision" ? Permissions.ApproveSales :
                action == "cancel" ? Permissions.CancelSales : Permissions.CreateSales;
            quotes.MapPost("/{id:int}/" + action, async (int id, OrderVersion input, HttpContext http, IIdentityService identity,
                QuotationService service, CancellationToken ct) =>
            {
                var grants = (await identity.GetProfileAsync(http.User.AccountId()!.Value, ct))!.Permissions;
                return Results.Ok(await service.TransitionAsync(id, action, input, http.Actor(), grants.Contains(Permissions.SelfApproveOrders),
                    grants.Contains(Permissions.ApproveOrdersAboveLimit), grants.Contains(Permissions.ApproveQuotationDiscount), ct));
            }).RequireAuthorization(grant).Produces<QuotationDetail>();
        }
        quotes.MapPost("/{id:int}/convert", async (int id, OrderVersion input, HttpContext http, QuotationService service, CancellationToken ct) =>
            Results.Ok(await service.ConvertAsync(id, input, http.Actor(), ct))).RequireAuthorization(Permissions.CreateSales, Permissions.ViewSales)
            .Produces<OrderDetail>().ProducesProblem(409);
        quotes.MapPost("/{id:int}/copy", async (int id, QuotationCopyInput input, HttpContext http, IIdentityService identity, QuotationService service, CancellationToken ct) =>
            Results.Ok(await service.CopyAsync(id, input, http.Actor(), (await identity.GetProfileAsync(http.User.AccountId()!.Value, ct))!.Permissions.Contains(Permissions.OverrideQuotationPrice), ct)))
            .RequireAuthorization(Permissions.CreateSales, Permissions.ViewSales).Produces<QuotationDetail>();
    }
}
