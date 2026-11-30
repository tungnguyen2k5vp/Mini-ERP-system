namespace MiniErp.Application.Reporting;

/// <summary>A selectable BI view and its report, period, source, and paging filters.</summary>
public sealed record BiFilter(DateOnly? From = null, DateOnly? To = null, Guid? WarehouseId = null, Guid? PartnerId = null,
    Guid? ProductId = null, Guid? CategoryId = null, string? Group = null, string? Grain = null, string? Search = null,
    int Page = 1, int Size = 25, string? Key = null);

/// <summary>The key, display label, and unit of one report value.</summary>
public sealed record BiColumn(string Key, string Label, string Unit);

/// <summary>A drill-down group and its visible values.</summary>
public sealed record BiRow(string Key, string Label, string? Href, Dictionary<string, decimal?> Values);

/// <summary>A report-wide measure and the definition used to calculate it.</summary>
public sealed record BiMetric(string Key, string Label, decimal? Value, string Unit, string Definition, string? Href = null);

/// <summary>A page of grouped BI results and metrics over the entire filtered report.</summary>
public sealed record BiReport(BiColumn[] Columns, BiRow[] Items, BiMetric[] Metrics, int PageNumber, int PageSize, int Total,
    DateOnly From, DateOnly To, DateTime AsOfUtc, string[] Notes);

/// <summary>A permitted source fact matching a report group.</summary>
public sealed record BiSource(string Id, string Number, string Kind, DateTime AtUtc, string? Href, decimal? Amount);

/// <summary>A page of source facts with the same bounds as its report.</summary>
public sealed record BiSources(BiSource[] Items, int PageNumber, int PageSize, int Total,
    DateOnly From, DateOnly To, DateTime AsOfUtc, string[] Notes);
