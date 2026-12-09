using SmartSearchSystem.Api.Models;

namespace SmartSearchSystem.Api.Services;

public class SearchFilters
{
    public string? SourceType { get; set; }
    public string? Status { get; set; }
    public string? Department { get; set; }
    public string? Category { get; set; }
    public string? Priority { get; set; }
    public string? EntityName { get; set; } // يُطبَّق على Sender/Receiver/Department كبحث نصي عام
    public DateTime? DateFrom { get; set; }
    public DateTime? DateTo { get; set; }
}

public class HybridSearchResult
{
    public long Total { get; set; }
    public List<(ArchiveRecord Record, double Score)> Hits { get; set; } = new();
    public SearchAggregations Aggregations { get; set; } = new();
}

public interface IOpenSearchService
{
    Task EnsureIndexAsync(CancellationToken ct = default);

    Task IndexBulkAsync(IEnumerable<ArchiveRecord> records, CancellationToken ct = default);

    Task<HybridSearchResult> HybridSearchAsync(
        string queryText,
        float[]? queryEmbedding,
        SearchFilters filters,
        int page,
        int pageSize,
        CancellationToken ct = default);

    Task<ArchiveRecord?> GetByNumberAsync(string number, CancellationToken ct = default);

    Task<List<(ArchiveRecord Record, double Score)>> FindRelatedAsync(
        float[] embedding, string excludeId, int size = 6, CancellationToken ct = default);
}
