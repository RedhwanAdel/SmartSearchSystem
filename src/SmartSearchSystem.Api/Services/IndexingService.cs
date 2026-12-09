using SmartSearchSystem.Api.Models;

namespace SmartSearchSystem.Api.Services;

public interface IIndexingService
{
    /// <summary>يقرأ الجداول الثلاثة من SQL Server، يولّد المتجهات عبر bge-m3، ويفهرس كل شيء في OpenSearch.</summary>
    Task<IndexingSummary> ReindexAllAsync(IProgress<string>? progress = null, CancellationToken ct = default);
}

public class IndexingSummary
{
    public int Documents { get; set; }
    public int Correspondences { get; set; }
    public int Transactions { get; set; }
    public int TotalIndexed => Documents + Correspondences + Transactions;
    public TimeSpan Duration { get; set; }
}

public class IndexingService : IIndexingService
{
    private readonly ISqlArchiveRepository _sql;
    private readonly IEmbeddingService _embeddings;
    private readonly IOpenSearchService _openSearch;
    private readonly ILogger<IndexingService> _logger;

    private const int EmbedBatchSize = 25;

    public IndexingService(
        ISqlArchiveRepository sql,
        IEmbeddingService embeddings,
        IOpenSearchService openSearch,
        ILogger<IndexingService> logger)
    {
        _sql = sql;
        _embeddings = embeddings;
        _openSearch = openSearch;
        _logger = logger;
    }

    public async Task<IndexingSummary> ReindexAllAsync(IProgress<string>? progress = null, CancellationToken ct = default)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        await _openSearch.EnsureIndexAsync(ct);

        progress?.Report("جاري قراءة الوثائق من قاعدة البيانات...");
        var documents = await _sql.GetAllDocumentsAsync(ct);
        var docRecords = documents.Select(MapDocument).ToList();
        await EmbedAndIndexAsync(docRecords, progress, "وثائق", ct);

        progress?.Report("جاري قراءة المراسلات من قاعدة البيانات...");
        var correspondences = await _sql.GetAllCorrespondencesAsync(ct);
        var corrRecords = correspondences.Select(MapCorrespondence).ToList();
        await EmbedAndIndexAsync(corrRecords, progress, "مراسلات", ct);

        progress?.Report("جاري قراءة المعاملات من قاعدة البيانات...");
        var transactions = await _sql.GetAllTransactionsAsync(ct);
        var trxRecords = transactions.Select(MapTransaction).ToList();
        await EmbedAndIndexAsync(trxRecords, progress, "معاملات", ct);

        sw.Stop();
        progress?.Report($"اكتملت الفهرسة خلال {sw.Elapsed.TotalSeconds:F1} ثانية.");

        return new IndexingSummary
        {
            Documents = docRecords.Count,
            Correspondences = corrRecords.Count,
            Transactions = trxRecords.Count,
            Duration = sw.Elapsed
        };
    }

    private async Task EmbedAndIndexAsync(List<ArchiveRecord> records, IProgress<string>? progress, string label, CancellationToken ct)
    {
        var total = records.Count;
        var done = 0;

        foreach (var batch in Chunk(records, EmbedBatchSize))
        {
            ct.ThrowIfCancellationRequested();

            var texts = batch.Select(BuildEmbeddingText).ToList();
            List<float[]> vectors;
            try
            {
                vectors = await _embeddings.EmbedBatchAsync(texts, ct);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "تعذر توليد المتجهات لدفعة من {Label} - سيتم فهرستها بدون embedding (سيقتصر البحث عليها على BM25).", label);
                vectors = batch.Select(_ => Array.Empty<float>()).ToList();
            }

            for (int i = 0; i < batch.Count; i++)
                batch[i].Embedding = vectors[i].Length > 0 ? vectors[i] : null;

            await _openSearch.IndexBulkAsync(batch, ct);

            done += batch.Count;
            progress?.Report($"{label}: تمت فهرسة {done}/{total}");
        }
    }

    private static IEnumerable<List<T>> Chunk<T>(List<T> source, int size)
    {
        for (int i = 0; i < source.Count; i += size)
            yield return source.GetRange(i, Math.Min(size, source.Count - i));
    }

    /// <summary>النص المُستخدم لتوليد متجه التضمين - دمج أهم الحقول النصية الدلالية للسجل.</summary>
    private static string BuildEmbeddingText(ArchiveRecord r) =>
        string.Join(" \n ", new[] { r.Title, r.Summary, r.Content, r.Keywords, r.Department, r.Category }
            .Where(s => !string.IsNullOrWhiteSpace(s)));

    private static string? ExtractLastNote(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var parts = text.Split(new[] { '.', '؟', '!' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return parts.LastOrDefault();
    }

    // ---- التحويل من صفوف SQL إلى النموذج الموحّد ----

    private static ArchiveRecord MapDocument(DocumentRow d) => new()
    {
        Id = $"Document-{d.Id}",
        RawId = d.Id,
        SourceType = "Document",
        Number = d.DocumentNumber,
        Title = d.Title,
        Summary = d.Summary,
        Content = d.Content,
        DocumentType = d.DocumentType,
        Department = d.Department,
        Employee = d.Author,
        Status = d.Status,
        SecurityLevel = d.SecurityLevel,
        Language = d.Language,
        Pages = d.Pages,
        FileSizeKB = d.FileSizeKB,
        PrimaryDate = d.CreatedDate,
        SecondaryDate = d.ModifiedDate,
        Tags = d.Tags,
        Keywords = d.Keywords,
        LastNote = ExtractLastNote(d.Content)
    };

    private static ArchiveRecord MapCorrespondence(CorrespondenceRow c) => new()
    {
        Id = $"Correspondence-{c.Id}",
        RawId = c.Id,
        SourceType = "Correspondence",
        Number = c.ReferenceNumber,
        Title = c.Subject,
        Content = c.Body,
        Department = null,
        Status = c.Status,
        Priority = c.Priority,
        Category = c.Category,
        Direction = c.Direction,
        Sender = c.Sender,
        Receiver = c.Receiver,
        AttachmentsCount = c.AttachmentsCount,
        PrimaryDate = c.ReceivedDate,
        SecondaryDate = c.DueDate,
        Keywords = c.Keywords,
        LastNote = ExtractLastNote(c.Body)
    };

    private static ArchiveRecord MapTransaction(TransactionRow t) => new()
    {
        Id = $"Transaction-{t.Id}",
        RawId = t.Id,
        SourceType = "Transaction",
        Number = t.TransactionNumber,
        Title = t.Subject,
        Content = t.Description,
        Department = t.CurrentDepartment,
        Employee = t.CurrentEmployee,
        Status = t.Status,
        Priority = t.Priority,
        Category = t.Category,
        WorkflowStep = t.WorkflowStep,
        Amount = t.Amount,
        PrimaryDate = t.StartedDate,
        SecondaryDate = t.CompletedDate,
        Keywords = t.Keywords,
        LastNote = ExtractLastNote(t.Description)
    };
}
