using System.IO.Compression;
using System.Xml.Linq;
using MiniErp.Application.Reporting;
using MiniErp.Infrastructure.Reporting;

namespace MiniErp.IntegrationTests;

public sealed class BiWorkbookTests
{
    [Fact]
    public void Export_retains_fractional_money_and_treats_untrusted_labels_as_text()
    {
        var report = new BiReport([new("net", "Doanh thu", "vnd")],
            [new("a", "=HYPERLINK(\"https://example.invalid\")", null, new() { ["net"] = 0.01m }),
             new("b", "Khách hàng <Minh An>", null, new() { ["net"] = null })],
            [new("total", "Doanh thu", 0.01m, "vnd", "Tổng chứng từ nguồn")], 1, 25, 2,
            new(2026, 11, 1), new(2026, 11, 28), new(2026, 11, 28, 10, 0, 0, DateTimeKind.Utc), ["Dữ liệu kiểm thử"]);
        using var stream = new MemoryStream(BiWorkbook.Create(report));
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
        Assert.NotNull(zip.GetEntry("[Content_Types].xml"));
        using var sheet = zip.GetEntry("xl/worksheets/sheet1.xml")!.Open();
        var xml = XDocument.Load(sheet);
        XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        Assert.Empty(xml.Descendants(ns + "f"));
        var formulaLabel = Assert.Single(xml.Descendants(ns + "c"), cell => cell.Value.StartsWith("=HYPERLINK", StringComparison.Ordinal));
        Assert.Equal("inlineStr", (string?)formulaLabel.Attribute("t"));
        Assert.Contains(xml.Descendants(ns + "c"), cell => (string?)cell.Attribute("t") == "n" && cell.Value == "0.01");
        Assert.Contains(xml.Descendants(ns + "t"), cell => cell.Value == "Khách hàng <Minh An>");
        Assert.Equal(2, xml.Descendants(ns + "row").Count(row => row.Elements(ns + "c").ElementAtOrDefault(1)?.Value is "a" or "b"));
    }
}
