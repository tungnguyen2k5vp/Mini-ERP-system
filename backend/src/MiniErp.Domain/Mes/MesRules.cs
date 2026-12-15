using System.Globalization;
using System.Text.RegularExpressions;

namespace MiniErp.Domain.Mes;

public enum MesOrderStatus : byte { Draft = 1, Released = 2, Completed = 3, Cancelled = 4 }
public enum MesStage : byte { Assembly = 1, Inspection = 2, Packaging = 3, Completed = 4 }
public enum MesOutcome : byte { Pass = 1, Fail = 2 }

public static partial class MesRules
{
    public const int MaxSerials = 1000;
    public const int MaxEvents = 500;
    public const int MaxAttempts = 100;
    public const int MaxTextLength = 300;

    public static string OrderNumber(int id) => "MO-" + id.ToString("D6", CultureInfo.InvariantCulture);

    public static string NormalizeSerial(string? serial)
    {
        var code = serial?.Trim();
        if (code is not { Length: >= 1 and <= 64 } ||
            code.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_' or '.' or '/')))
            throw ErpException.Invalid("invalid_mes_serial", "Serial cần từ 1 đến 64 ký tự ASCII gồm chữ, số hoặc - _ . /.");
        return code.ToUpperInvariant();
    }

    public static string NormalizeStation(string? station) => StationCode(StageForStation(station));

    // ponytail: Fixed stations for this route. Version the route when cross-stage rework is introduced.
    public static MesStage StageForStation(string? station) => station?.Trim().ToUpperInvariant() switch
    {
        "ASSEMBLY-01" => MesStage.Assembly,
        "INSPECTION-01" => MesStage.Inspection,
        "PACKAGING-01" => MesStage.Packaging,
        _ => throw ErpException.Invalid("invalid_mes_station", "Chọn một trong ba mã trạm sản xuất hợp lệ.")
    };

    public static string StationCode(MesStage stage) => stage switch
    {
        MesStage.Assembly => "ASSEMBLY-01",
        MesStage.Inspection => "INSPECTION-01",
        MesStage.Packaging => "PACKAGING-01",
        _ => throw new ArgumentOutOfRangeException(nameof(stage))
    };

    public static string StageName(MesStage stage) => stage switch
    {
        MesStage.Assembly => "Lắp ráp",
        MesStage.Inspection => "Kiểm tra",
        MesStage.Packaging => "Đóng gói",
        MesStage.Completed => "Hoàn tất",
        _ => throw new ArgumentOutOfRangeException(nameof(stage))
    };

    public static DateTimeOffset? ParseStationTime(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return null;
        var value = input.Trim();
        if (!StationTimePattern().IsMatch(value) ||
            !DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
            throw ErpException.Invalid("invalid_mes_time", "Thời gian tại trạm cần định dạng ISO 8601 kèm múi giờ.");
        return parsed.ToUniversalTime();
    }

    public static string? NormalizeText(string? value, string code, string label)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var text = value.Trim().ReplaceLineEndings("\n");
        if (text.Length > MaxTextLength)
            throw ErpException.Invalid(code, $"{label} cần tối đa {MaxTextLength} ký tự.");
        return text;
    }

    [GeneratedRegex(@"\A[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}(?::[0-9]{2}(?:\.[0-9]{1,7})?)?(?:Z|[+-][0-9]{2}:[0-9]{2})\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex StationTimePattern();
}
