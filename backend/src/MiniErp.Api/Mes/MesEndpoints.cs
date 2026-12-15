using Microsoft.AspNetCore.Http.Features;
using MiniErp.Api.Auth;
using MiniErp.Application.Auth;
using MiniErp.Application.Mes;
using MiniErp.Domain;
using MiniErp.Domain.Mes;
using MiniErp.Infrastructure.Mes;

namespace MiniErp.Api.Mes;

internal static class MesEndpoints
{
    public static void MapMes(this RouteGroupBuilder api)
    {
        var mes = api.MapGroup("/mes").WithTags("MES").RequireAuthorization(Permissions.ViewMes);
        mes.MapGet("/options", (TimeProvider clock) => TypedResults.Ok(new MesOptions(clock.GetUtcNow(), MesService.Stations)))
            .WithName("GetMesOptions");
        mes.MapGet("/products", async (string? search, bool? includeInactive, int? page, int? pageSize,
            HttpContext http, IIdentityService identity, MesService service, CancellationToken ct) =>
        {
            var (number, size) = ApiPaging.Validate(page, pageSize, search);
            if (size > 50) throw ErpException.Invalid("invalid_paging", "Tìm tối đa 50 sản phẩm mỗi trang.");
            if (includeInactive == true && !(await Grants(http, identity, ct)).Contains(Permissions.ViewMesQuality))
                throw ErpException.Forbidden("mes_quality_required", "Cần quyền chất lượng để lọc sản phẩm lịch sử đã ngừng sử dụng.");
            return TypedResults.Ok(await service.ProductsAsync(search, number, size, ct, includeInactive == true));
        }).WithName("SearchMesProducts");
        mes.MapGet("/orders", async (string? search, MesOrderStatus? status, int? page, int? pageSize, MesService service, CancellationToken ct) =>
        {
            var (number, size) = ApiPaging.Validate(page, pageSize, search);
            return TypedResults.Ok(await service.ListAsync(search, status, number, size, ct));
        }).WithName("ListMesOrders");
        mes.MapPost("/orders", async (MesOrderInput input, HttpContext http, MesService service, CancellationToken ct) =>
        {
            var detail = await service.CreateAsync(input, http.Actor(), ct);
            return TypedResults.Created($"/api/v1/mes/orders/{detail.Order.Id}", detail);
        }).RequireAuthorization(Permissions.ManageMes).WithName("CreateMesOrder");
        mes.MapGet("/orders/{id:int}", async (int id, string? search, MesStage? stage, int? page, int? pageSize, MesService service, CancellationToken ct) =>
        {
            var (number, size) = ApiPaging.Validate(page, pageSize, search);
            return TypedResults.Ok(await service.DetailAsync(id, search, stage, number, size, ct));
        }).WithName("ReadMesOrder");
        foreach (var action in new[] { "release", "cancel" })
        {
            mes.MapPost("/orders/{id:int}/" + action, async (int id, MesOrderCommand input, HttpContext http, MesService service, CancellationToken ct) =>
                TypedResults.Ok(await service.CommandAsync(id, action, input, http.Actor(), ct)))
                .RequireAuthorization(Permissions.ManageMes).WithName(action == "release" ? "ReleaseMesOrder" : "CancelMesOrder");
        }
        mes.MapGet("/serials/{id:guid}", async (Guid id, int? page, int? pageSize, MesService service, CancellationToken ct) =>
        {
            var (number, size) = ApiPaging.Validate(page, pageSize);
            return TypedResults.Ok(await service.SerialAsync(id, number, size, ct));
        }).WithName("TraceMesSerial");
        mes.MapGet("/events/{id:guid}", async (Guid id, MesService service, CancellationToken ct) =>
            TypedResults.Ok(await service.EventAsync(id, ct))).WithName("ReadMesEvent");
        mes.MapPost("/orders/{id:int}/events", async (int id, MesEventInput input, HttpContext http,
            IIdentityService identity, MesService service, CancellationToken ct) =>
        {
            await RequireStations([input], http, identity, ct);
            var result = await service.RecordAsync(id, [input], http.Actor(), "api", ct);
            return TypedResults.Ok(result.Results[0]);
        }).WithName("RecordMesEvent");
        mes.MapPost("/orders/{id:int}/events/batch", async (int id, MesBatchInput input, HttpContext http,
            IIdentityService identity, MesService service, CancellationToken ct) =>
        {
            await RequireStations(input.Events, http, identity, ct);
            return TypedResults.Ok(await service.RecordAsync(id, input.Events, http.Actor(), "api", ct));
        }).WithName("RecordMesEvents");
        mes.MapPost("/orders/{id:int}/events/csv", async (int id, HttpContext http, IIdentityService identity,
            MesService service, CancellationToken ct) =>
        {
            var limit = http.Features.Get<IHttpMaxRequestBodySizeFeature>();
            if (limit is { IsReadOnly: false }) limit.MaxRequestBodySize = MesCsv.MaximumBytes;
            var parsed = await MesCsv.ReadAsync(http.Request, ct);
            await RequireStations(parsed.Events, http, identity, ct, parsed.Lines);
            return TypedResults.Ok(await service.RecordAsync(id, parsed.Events, http.Actor(), "csv", ct, parsed.Lines));
        }).WithName("ImportMesCsv");
        mes.MapGet("/orders/{id:int}/events/sample.csv", async (int id, MesService service, CancellationToken ct) =>
            Results.File(MesCsv.Sample(await service.SampleEventAsync(id, ct)), "text/csv; charset=utf-8", $"MES-{id}-sample.csv"))
            .WithName("DownloadMesCsvSample");
        mes.MapGet("/quality", async ([AsParameters] MesQuery query, MesReport report, CancellationToken ct) =>
            TypedResults.Ok(await report.RunAsync(query.Filter(), ct)))
            .RequireAuthorization(Permissions.ViewMesQuality).WithName("ReadMesQuality");
        mes.MapGet("/events", async ([AsParameters] MesQuery query, MesReport report, CancellationToken ct) =>
            TypedResults.Ok(await report.EventsAsync(query.Filter(), ct))).WithName("ListMesEvents");
    }

    private static async Task RequireStations(MesEventInput[]? events, HttpContext http, IIdentityService identity, CancellationToken ct,
        IReadOnlyList<int>? sourceLines = null)
    {
        if (events is not { Length: >= 1 and <= MesRules.MaxEvents } || events.Any(x => x is null))
            throw ErpException.Invalid("invalid_mes_events", $"Nhập từ 1 đến {MesRules.MaxEvents} sự kiện hợp lệ.");
        var grants = await Grants(http, identity, ct);
        for (var index = 0; index < events.Length; index++)
        {
            try
            {
                var permission = MesRules.StageForStation(events[index].StationCode) == MesStage.Inspection ? Permissions.InspectMes : Permissions.RecordMes;
                if (!grants.Contains(permission))
                    throw ErpException.Forbidden("mes_station_forbidden", "Bạn chưa có quyền ghi kết quả tại trạm này.");
            }
            catch (ErpException error) when (sourceLines is not null)
            {
                throw new ErpException(error.Kind, error.Code, $"Dòng {sourceLines[index]}, stationCode: {error.Message}");
            }
        }
    }

    private static async Task<HashSet<string>> Grants(HttpContext http, IIdentityService identity, CancellationToken ct) =>
        ((await identity.GetProfileAsync(http.User.AccountId()!.Value, ct))?.Permissions ?? []).ToHashSet(StringComparer.Ordinal);
}

internal sealed record MesQuery(DateOnly? From, DateOnly? To, int? OrderId, Guid? ProductId, MesStage? Stage, int? Attempt,
    string? Serial, int? Page, int? PageSize)
{
    public MesReportFilter Filter()
    {
        var (page, size) = ApiPaging.Validate(Page, PageSize);
        return new(From, To, OrderId, ProductId, Stage, Attempt, Serial, page, size);
    }
}
