using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;
using MiniErp.Application.Reporting;

namespace MiniErp.Infrastructure.Reporting;

public static class BiWorkbook
{
    public static byte[] Create(BiReport report)
    {
        XNamespace sheet = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        XNamespace package = "http://schemas.openxmlformats.org/package/2006/relationships";
        XNamespace relations = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        XNamespace types = "http://schemas.openxmlformats.org/package/2006/content-types";
        var data = new XElement(sheet + "sheetData");
        var rowNumber = 0;
        void Row(IEnumerable<object?> values) => data.Add(new XElement(sheet + "row", new XAttribute("r", ++rowNumber),
            values.Select(value => value is decimal number
                ? new XElement(sheet + "c", new XAttribute("t", "n"), new XElement(sheet + "v", number.ToString(CultureInfo.InvariantCulture)))
                : new XElement(sheet + "c", new XAttribute("t", "inlineStr"), new XElement(sheet + "is",
                    new XElement(sheet + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), value?.ToString() ?? ""))))));
        Row(["MiniErp · Phân tích quản trị", report.From.ToString("yyyy-MM-dd"), report.To.ToString("yyyy-MM-dd")]);
        Row(["Cập nhật UTC", report.AsOfUtc.ToString("O")]);
        foreach (var note in report.Notes) Row([note]);
        Row(["Chỉ số", "Giá trị", "Đơn vị", "Định nghĩa"]);
        foreach (var metric in report.Metrics) Row([metric.Label, metric.Value, metric.Unit, metric.Definition]);
        Row([]);
        Row(new object?[] { "Nhóm", "Mã nguồn", "Liên kết" }.Concat(report.Columns.Select(column => (object?)(column.Label + " (" + column.Unit + ")"))));
        foreach (var item in report.Items)
            Row(new object?[] { item.Label, item.Key, item.Href }.Concat(report.Columns.Select(column => (object?)item.Values.GetValueOrDefault(column.Key))));

        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, true))
        {
            void Write(string name, XElement root)
            {
                using var stream = zip.CreateEntry(name, CompressionLevel.Fastest).Open();
                new XDocument(root).Save(stream);
            }
            Write("[Content_Types].xml", new XElement(types + "Types",
                new XElement(types + "Default", new XAttribute("Extension", "rels"), new XAttribute("ContentType", "application/vnd.openxmlformats-package.relationships+xml")),
                new XElement(types + "Default", new XAttribute("Extension", "xml"), new XAttribute("ContentType", "application/xml")),
                new XElement(types + "Override", new XAttribute("PartName", "/xl/workbook.xml"), new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml")),
                new XElement(types + "Override", new XAttribute("PartName", "/xl/worksheets/sheet1.xml"), new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"))));
            Write("_rels/.rels", new XElement(package + "Relationships", new XElement(package + "Relationship", new XAttribute("Id", "rId1"), new XAttribute("Type", relations.NamespaceName + "/officeDocument"), new XAttribute("Target", "xl/workbook.xml"))));
            Write("xl/workbook.xml", new XElement(sheet + "workbook", new XAttribute(XNamespace.Xmlns + "r", relations),
                new XElement(sheet + "sheets", new XElement(sheet + "sheet", new XAttribute("name", "PhanTich"), new XAttribute("sheetId", 1), new XAttribute(relations + "id", "rId1")))));
            Write("xl/_rels/workbook.xml.rels", new XElement(package + "Relationships", new XElement(package + "Relationship", new XAttribute("Id", "rId1"), new XAttribute("Type", relations.NamespaceName + "/worksheet"), new XAttribute("Target", "worksheets/sheet1.xml"))));
            Write("xl/worksheets/sheet1.xml", new XElement(sheet + "worksheet", data));
        }
        return output.ToArray();
    }
}
