namespace ApiAggregator.Core.Models;

public enum SortField
{
    Relevance,
    Date,
    Title
}

public enum SortDirection
{
    Descending,
    Ascending
}

public sealed class AggregationQuery
{
    public string Query { get; set; } = "dotnet";
    public string? Category { get; set; }
    public string? Source { get; set; }
    public DateTimeOffset? FromDate { get; set; }
    public DateTimeOffset? ToDate { get; set; }
    public SortField SortBy { get; set; } = SortField.Relevance;
    public SortDirection SortOrder { get; set; } = SortDirection.Descending;
    public int LimitPerProvider { get; set; } = 10;
}
