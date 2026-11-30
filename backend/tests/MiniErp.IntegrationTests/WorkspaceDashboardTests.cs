using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using MiniErp.Application.Auth;
using MiniErp.Application.Reporting;
using MiniErp.Infrastructure.Reporting;

namespace MiniErp.IntegrationTests;

[Collection("SqlServer")]
public sealed class WorkspaceDashboardTests(ErpFixture fixture)
{
    [SqlServerFact]
    public async Task Warehouse_workspace_preserves_report_and_financial_permissions()
    {
        using var admin = await fixture.AuthenticatedClientAsync();
        var email = $"workspace-{Guid.NewGuid():N}@minierp.example";
        var password = Guid.NewGuid().ToString("N") + "Aa8!";
        using var created = await admin.PostAsJsonAsync("/api/v1/users", new CreateUserRequest(email, "Kho kiểm thử tổng quan", password, "Warehouse Staff"));
        created.EnsureSuccessStatusCode();
        using var warehouse = await fixture.AuthenticatedClientAsync(email, password);
        var board = await warehouse.GetFromJsonAsync<DashboardResponse>("/api/v1/reports/workspace");
        Assert.Contains(board!.Metrics, metric => metric.Key == "stockSkuCount" && metric.Label.Contains("hiện tại", StringComparison.Ordinal));
        Assert.DoesNotContain(board.Metrics, metric => metric.Key is "revenue" or "costOfGoods" or "grossProfit" or "receivable" or "payable" or "users" or "roles" or "auditEvents");
        Assert.Empty(board.ProfitTrend);
        Assert.Empty(board.TopProducts);
        Assert.DoesNotContain(board.Alerts, alert => alert.Href.StartsWith("/bao-cao", StringComparison.Ordinal));
        using var dashboard = await warehouse.GetAsync("/api/v1/reports/dashboard");
        using var bi = await warehouse.GetAsync("/api/v1/reports/bi/warehouse");
        using var workbook = await warehouse.GetAsync("/api/v1/reports/bi/warehouse/workbook");
        Assert.Equal(HttpStatusCode.Forbidden, dashboard.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, bi.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, workbook.StatusCode);
        await using var scope = fixture.Services.CreateAsyncScope();
        var mixed = Permissions.All.Where(grant => grant != Permissions.ViewReports).ToHashSet(StringComparer.Ordinal);
        var operational = await scope.ServiceProvider.GetRequiredService<OperationsReport>().DashboardAsync(null, null, mixed, default, workspace: true);
        Assert.All(operational.Metrics, metric => Assert.Equal("stockSkuCount", metric.Key));
        Assert.Empty(operational.ProfitTrend);
        Assert.Empty(operational.TopProducts);
        Assert.DoesNotContain(operational.Alerts, alert => alert.Href.StartsWith("/mua-hang", StringComparison.Ordinal) ||
            alert.Href.StartsWith("/ban-hang", StringComparison.Ordinal) || alert.Href.StartsWith("/tai-chinh", StringComparison.Ordinal));
    }
}
