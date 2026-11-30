namespace MiniErp.Application.Catalog;

public sealed record ProductUnitInput(decimal Factor, bool IsActive, byte[]? Version);
public sealed record ProductUnitChoice(Guid UnitId, string Name, decimal Factor, bool IsBase, bool IsActive, byte[]? Version);
