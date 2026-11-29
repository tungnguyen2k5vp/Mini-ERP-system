namespace MiniErp.Application.Catalog;

/// <summary>Register a barcode for a product unit or change its active state with the current version.</summary>
public sealed record BarcodeInput(string Code, Guid UnitId, bool IsActive, byte[]? Version = null);

/// <summary>A registered barcode and the conversion frozen when it was assigned.</summary>
public sealed record BarcodeRow(string Code, Guid ProductId, Guid UnitId, string UnitName, decimal UnitFactor,
    bool IsActive, bool CanScan, byte[] Version);

/// <summary>Look up one complete barcode in the specified operational context.</summary>
public sealed record BarcodeScanInput(string Code, string Context);

/// <summary>The scanned product and frozen package conversion.</summary>
public sealed record BarcodeScanResult(string Code, Guid ProductId, string Sku, string ProductName,
    Guid UnitId, string UnitName, decimal UnitFactor, Guid BaseUnitId);
