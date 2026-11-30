using MiniErp.Api.Auth;
using MiniErp.Application.Auth;
using MiniErp.Application.Reporting;
using MiniErp.Domain;
using MiniErp.Infrastructure.Reporting;

namespace MiniErp.Api.Reporting;

internal static class BiEndpoints
{
    public static void MapBiReports(this RouteGroupBuilder api)
    {
        var reports = api.MapGroup("/reports/bi/{section}").WithTags("Reports").RequireAuthorization(Permissions.ViewReports);
        reports.MapGet("", async (string section, [AsParameters] BiQuery query, HttpContext http,
            IIdentityService identity, SalesAnalysis sales, PurchasingAnalysis purchasing, WarehouseAnalysis warehouse, CancellationToken ct) =>
            TypedResults.Ok(await Run(section, query.Filter(), await Grants(section, http, identity, ct), sales, purchasing, warehouse, ct)))
            .WithName("ReadBusinessAnalysis").ProducesProblem(400).ProducesProblem(403);
        reports.MapGet("/sources", async (string section, [AsParameters] BiQuery query, HttpContext http,
            IIdentityService identity, SalesAnalysis sales, PurchasingAnalysis purchasing, WarehouseAnalysis warehouse, CancellationToken ct) =>
        {
            var filter = query.Filter();
            var grants = await Grants(section, http, identity, ct);
            var sources = section switch
            {
                "sales" => await sales.SourcesAsync(filter, grants, ct),
                "purchasing" => await purchasing.SourcesAsync(filter, grants, ct),
                _ => await warehouse.SourcesAsync(filter, grants, ct)
            };
            return TypedResults.Ok(sources);
        }).WithName("ReadBusinessAnalysisSources").ProducesProblem(400).ProducesProblem(403);
        reports.MapGet("/workbook", async (string section, [AsParameters] BiQuery query, HttpContext http,
            IIdentityService identity, SalesAnalysis sales, PurchasingAnalysis purchasing, WarehouseAnalysis warehouse, CancellationToken ct) =>
        {
            var filter = query.Filter() with { Page = 1, Size = 5_001 };
            var report = await Run(section, filter, await Grants(section, http, identity, ct), sales, purchasing, warehouse, ct);
            if (report.Total > 5_000)
                throw ErpException.Invalid("bi_export_limit", "Báo cáo có hơn 5.000 dòng. Thu hẹp bộ lọc rồi xuất lại.");
            return Results.File(BiWorkbook.Create(report), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                $"MiniErp-{section}-{report.From:yyyyMMdd}-{report.To:yyyyMMdd}.xlsx");
        }).WithName("ExportBusinessAnalysis").ProducesProblem(400).ProducesProblem(403);
    }

    private static Task<BiReport> Run(string section, BiFilter filter, HashSet<string> grants, SalesAnalysis sales,
        PurchasingAnalysis purchasing, WarehouseAnalysis warehouse, CancellationToken ct) => section switch
        {
            "sales" => sales.RunAsync(filter, grants, ct),
            "purchasing" => purchasing.RunAsync(filter, grants, ct),
            _ => warehouse.RunAsync(filter, grants, ct)
        };

    private static async Task<HashSet<string>> Grants(string section, HttpContext http, IIdentityService identity, CancellationToken ct)
    {
        var grant = section switch
        {
            "sales" => Permissions.ViewSales,
            "purchasing" => Permissions.ViewPurchasing,
            "warehouse" => Permissions.ViewInventory,
            _ => throw ErpException.Invalid("invalid_bi_section", "Chọn báo cáo bán hàng, mua hàng hoặc kho.")
        };
        var grants = ((await identity.GetProfileAsync(http.User.AccountId()!.Value, ct))?.Permissions ?? []).ToHashSet(StringComparer.Ordinal);
        if (!grants.Contains(grant)) throw ErpException.Forbidden("bi_forbidden", "Bạn chưa có quyền xem báo cáo của phân hệ này.");
        return grants;
    }
}

internal sealed record BiQuery(DateOnly? From, DateOnly? To, Guid? WarehouseId, Guid? PartnerId, Guid? ProductId,
    Guid? CategoryId, string? Group, string? Grain, string? Search, int? Page, int? PageSize, string? Key)
{
    public BiFilter Filter()
    {
        var (page, size) = ApiPaging.Validate(Page, PageSize, Search);
        if (Group?.Length > 30 || Grain?.Length > 10 || Key?.Length > 100)
            throw ErpException.Invalid("invalid_bi_filter", "Bộ lọc báo cáo không hợp lệ.");
        return new(From, To, WarehouseId, PartnerId, ProductId, CategoryId, Group, Grain, Search, page, size, Key);
    }
}
