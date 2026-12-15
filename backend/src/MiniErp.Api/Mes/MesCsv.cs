using System.Globalization;
using System.Text;
using Microsoft.VisualBasic.FileIO;
using MiniErp.Application.Mes;
using MiniErp.Domain;
using MiniErp.Domain.Mes;

namespace MiniErp.Api.Mes;

internal static class MesCsv
{
    public const int MaximumBytes = 1_048_576;
    public const string Header = "eventId,serial,stationCode,outcome,occurredAtUtc,note";

    public static async Task<(MesEventInput[] Events, int[] Lines)> ReadAsync(HttpRequest request, CancellationToken ct)
    {
        if (!string.Equals(request.ContentType?.Split(';')[0].Trim(), "text/csv", StringComparison.OrdinalIgnoreCase))
            throw new BadHttpRequestException("Use text/csv.", StatusCodes.Status415UnsupportedMediaType);
        if (request.ContentLength > MaximumBytes)
            throw new BadHttpRequestException("CSV exceeds the limit.", StatusCodes.Status413PayloadTooLarge);
        var buffer = new byte[MaximumBytes + 1];
        var size = await request.Body.ReadAtLeastAsync(buffer.AsMemory(), buffer.Length, throwOnEndOfStream: false, ct);
        if (size > MaximumBytes)
            throw new BadHttpRequestException("CSV exceeds the limit.", StatusCodes.Status413PayloadTooLarge);
        string text;
        try { text = new UTF8Encoding(false, true).GetString(buffer, 0, size).TrimStart('\uFEFF'); }
        catch (DecoderFallbackException) { throw Invalid("Tệp cần mã hóa UTF-8 hợp lệ."); }
        using var parser = new TextFieldParser(new StringReader(text))
        {
            TextFieldType = FieldType.Delimited, HasFieldsEnclosedInQuotes = true, TrimWhiteSpace = false
        };
        parser.SetDelimiters(",");
        try
        {
            var header = parser.ReadFields();
            if (header is null || !header.Select(x => x.Trim()).SequenceEqual(Header.Split(','), StringComparer.OrdinalIgnoreCase))
                throw Invalid("Dòng đầu cần đúng sáu cột: " + Header + ".");
            var events = new List<MesEventInput>();
            var lines = new List<int>();
            while (!parser.EndOfData)
            {
                var line = checked((int)parser.LineNumber);
                var fields = parser.ReadFields();
                if (events.Count >= MesRules.MaxEvents)
                    throw Invalid($"Tệp có hơn {MesRules.MaxEvents} dòng dữ liệu. Chia tệp rồi nhập lại.");
                if (fields is not { Length: 6 }) throw Invalid($"Dòng {line}: cần đúng sáu cột, dùng dấu nháy kép nếu ghi chú có dấu phẩy hoặc xuống dòng.");
                if (!Guid.TryParseExact(fields[0].Trim(), "D", out var id) || id == Guid.Empty)
                    throw Invalid($"Dòng {line}, eventId: cần UUID hợp lệ.");
                var outcome = fields[3].Trim().ToUpperInvariant() switch
                {
                    "PASS" => MesOutcome.Pass,
                    "FAIL" => MesOutcome.Fail,
                    _ => throw Invalid($"Dòng {line}, outcome: cần PASS hoặc FAIL.")
                };
                events.Add(new(id, fields[1], fields[2], outcome, Empty(fields[4]), Empty(fields[5])));
                lines.Add(line);
            }
            if (events.Count == 0) throw Invalid("Tệp cần ít nhất một dòng kết quả.");
            return (events.ToArray(), lines.ToArray());
        }
        catch (MalformedLineException)
        {
            throw Invalid($"Dòng {parser.ErrorLineNumber.ToString(CultureInfo.InvariantCulture)}: cấu trúc dấu phân cách hoặc dấu nháy CSV không hợp lệ.");
        }
    }

    public static byte[] Sample(MesEventInput? example)
    {
        var text = Header + "\r\n";
        if (example is not null)
            text += $"{example.EventId:D},{example.Serial},{example.StationCode},PASS,,Kết quả trạm giả lập\r\n";
        return [0xef, 0xbb, 0xbf, .. Encoding.UTF8.GetBytes(text)];
    }

    private static string? Empty(string text) => string.IsNullOrWhiteSpace(text) ? null : text;
    private static ErpException Invalid(string message) => ErpException.Invalid("invalid_mes_csv", message);
}
