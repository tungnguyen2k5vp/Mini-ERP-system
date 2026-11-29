namespace MiniErp.Domain.Catalog;

public sealed class ProductBarcode
{
    public string Code { get; init; } = "";
    public Guid ProductId { get; init; }
    public Guid UnitId { get; init; }
    public Guid BaseUnitId { get; init; }
    public LookupKind UnitKind { get; private set; } = LookupKind.Unit;
    public decimal UnitFactor { get; init; }
    public bool IsActive { get; set; }
    public byte[] Version { get; private set; } = [];

    public static string Normalize(string? value)
    {
        var code = value?.TrimEnd('\r', '\n') ?? "";
        if (code.Length is < 1 or > 80 || code.Any(c => c is < '!' or > '~'))
            throw ErpException.Invalid("invalid_barcode", "Nhập mã từ 1 đến 80 ký tự ASCII in được, không có khoảng trắng.");
        return code;
    }
}
