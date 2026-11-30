using System.Data;
using System.Diagnostics;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiniErp.Application.Catalog;
using MiniErp.Infrastructure.Persistence;

namespace MiniErp.IntegrationTests;

[Collection("SqlServer")]
public sealed class ProductLookupCapacityTests(ErpFixture fixture)
{
    [CapacityFact]
    public async Task Compare_legacy_and_bounded_lookup_at_ten_and_one_hundred_thousand_products()
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var connection = db.Database.GetConnectionString()!;
        var database = new SqlConnectionStringBuilder(connection).InitialCatalog;
        Assert.StartsWith("MiniErp_Test_V3_Performance_", database);
        Assert.Equal(0, await db.Products.CountAsync()); // Fresh dedicated capacity DB; never clear an existing catalog.
        using var client = await fixture.AuthenticatedClientAsync();
        var code = "CP-" + Guid.NewGuid().ToString("N")[..8];
        var category = await Lookup(client, "categories", code);
        var unit = await Lookup(client, "units", code);
        var output = Path.GetFullPath("../../../../../../.work/v3/capacity", AppContext.BaseDirectory);
        Directory.CreateDirectory(output);
        var results = new List<object>();
        await using var sql = new SqlConnection(connection);
        await sql.OpenAsync();
        foreach (var count in new[] { 10_000, 100_000 })
        {
            using var table = new DataTable();
            foreach (var (name, type) in new (string, Type)[] { ("Id",typeof(Guid)), ("Sku",typeof(string)), ("Name",typeof(string)),
                ("CategoryKind",typeof(byte)), ("CategoryId",typeof(Guid)), ("UnitKind",typeof(byte)), ("UnitId",typeof(Guid)),
                ("PurchasePrice",typeof(decimal)), ("SalePrice",typeof(decimal)), ("MinimumStock",typeof(decimal)),
                ("IsActive",typeof(bool)), ("CreatedAtUtc",typeof(DateTime)), ("UpdatedAtUtc",typeof(DateTime)) }) table.Columns.Add(name, type);
            for (var i = count == 10_000 ? 0 : 10_000; i < count; i++)
                table.Rows.Add(Guid.NewGuid(), $"{code}-{i:D6}", $"Năng lực tra cứu {i:D6}", (byte)1, category.Id, (byte)2, unit.Id,
                    123.45m, 200m, 5m, true, DateTime.UtcNow, DateTime.UtcNow);
            using (var bulk = new SqlBulkCopy(sql, SqlBulkCopyOptions.CheckConstraints, null) { DestinationTableName = "catalog.Products", BatchSize = 5000, BulkCopyTimeout = 120 })
            {
                foreach (DataColumn column in table.Columns) bulk.ColumnMappings.Add(column.ColumnName, column.ColumnName);
                await bulk.WriteToServerAsync(table);
            }
            var endpoints = new Dictionary<string, string>
            {
                ["legacy"] = "/api/v1/orders/options?kind=2",
                ["metadata"] = "/api/v1/orders/options?kind=2&includeProducts=false",
                ["exactSku"] = $"/api/v1/orders/product-search?kind=2&search={code}-005000",
                ["name"] = "/api/v1/orders/product-search?kind=2&search=" + Uri.EscapeDataString("Năng lực tra cứu")
            };
            var measurements = new Dictionary<string, Measurement>();
            foreach (var (name, path) in endpoints)
            {
                var samples = new List<double>();
                var bytes = 0;
                int? failure = null;
                for (var i = 0; i < 22; i++)
                {
                    var watch = Stopwatch.StartNew();
                    using var response = await client.GetAsync(path);
                    if (!response.IsSuccessStatusCode)
                    {
                        Assert.True(name == "legacy", $"{count} products / {name}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
                        failure = (int)response.StatusCode;
                        break;
                    }
                    var body = await response.Content.ReadAsByteArrayAsync();
                    watch.Stop(); bytes = body.Length;
                    if (i >= 2) samples.Add(watch.Elapsed.TotalMilliseconds);
                }
                samples.Sort();
                measurements[name] = new(bytes, samples.Count == 20 ? Math.Round(samples[9], 2) : null,
                    samples.Count == 20 ? Math.Round(samples[18], 2) : null, failure);
            }
            Assert.InRange(measurements["exactSku"].ResponseBytes, 1, 1000);
            if (measurements["legacy"].FailureStatus is null)
                Assert.True(measurements["exactSku"].ResponseBytes < measurements["legacy"].ResponseBytes / 100);
            var reads = new Dictionary<string, object>();
            foreach (var name in new[] { "legacy", "exactSku" })
            {
                var messages = new List<string>();
                void Capture(object _, SqlInfoMessageEventArgs args) => messages.Add(args.Message);
                sql.InfoMessage += Capture;
                try
                {
                    await using var command = sql.CreateCommand();
                    command.CommandText = "SET STATISTICS IO ON; SET STATISTICS TIME ON; SELECT p.Id,p.Sku,p.Name,p.PurchasePrice,p.SalePrice FROM catalog.Products p WHERE p.IsActive=1" +
                        (name == "exactSku" ? " AND p.Sku=@Sku" : "") + " ORDER BY p.Sku; SET STATISTICS IO OFF; SET STATISTICS TIME OFF;";
                    command.Parameters.Add("@Sku", SqlDbType.VarChar, 32).Value = code + "-005000";
                    var watch = Stopwatch.StartNew();
                    await using (var reader = await command.ExecuteReaderAsync())
                    { do { while (await reader.ReadAsync()) { } } while (await reader.NextResultAsync()); }
                    watch.Stop();
                    var text = string.Join('\n', messages);
                    await File.WriteAllTextAsync(Path.Combine(output, $"sql-{count}-{name}.txt"), text);
                    var matches = Regex.Matches(text, @"logical reads (\d+)");
                    Assert.NotEmpty(matches);
                    reads[name] = new { elapsedMilliseconds = Math.Round(watch.Elapsed.TotalMilliseconds, 2),
                        logicalReads = matches.Sum(match => int.Parse(match.Groups[1].Value)) };
                }
                finally { sql.InfoMessage -= Capture; }
            }
            results.Add(new { products = count, warmups = 2, samplesPerEndpoint = 20, measurements, equivalentSql = reads });
            await File.WriteAllTextAsync(Path.Combine(output, "results.json"), JsonSerializer.Serialize(results, new JsonSerializerOptions { WriteIndented = true }));
        }
    }

    private static async Task<LookupResponse> Lookup(HttpClient client, string resource, string code)
    {
        using var response = await client.PostAsJsonAsync("/api/v1/" + resource, new LookupInput(code, code, true, null));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<LookupResponse>())!;
    }
    private sealed record Measurement(int ResponseBytes, double? P50Milliseconds, double? P95Milliseconds, int? FailureStatus);
}

public sealed class CapacityFactAttribute : FactAttribute
{
    public CapacityFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("MINIERP_RUN_CAPACITY") != "1")
            Skip = "Opt-in capacity measurement: set MINIERP_RUN_CAPACITY=1 and use a fresh MiniErp_Test_V3_Performance_* database.";
    }
}
