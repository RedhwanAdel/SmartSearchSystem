using System.Text.Json;
using SmartSearchSystem.Api.Models;

namespace SmartSearchSystem.Api.Services;

public interface IGeneralSearchService
{
    Task<GeneralChatResponse> AnswerAsync(GeneralChatRequest request, CancellationToken ct = default);
}

/// <summary>
/// "البحث العام": يحوّل سؤال المستخدم الحر إلى استعلام OpenSearch (فلاتر + نص + تجميعات)
/// عبر IQueryUnderstandingService، ينفّذ بحثاً هجيناً (BM25 + kNN)، ثم يطلب من النموذج
/// اللغوي صياغة إجابة عربية موجزة تلخّص النتائج والتوزيعات، تماماً كما في واجهة "البحث العام".
/// </summary>
public class GeneralSearchService : IGeneralSearchService
{
    private readonly IQueryUnderstandingService _queryUnderstanding;
    private readonly IEmbeddingService _embeddings;
    private readonly IOpenSearchService _openSearch;
    private readonly ChatServiceRouter _chatRouter;
    private readonly ILogger<GeneralSearchService> _logger;

    public GeneralSearchService(
        IQueryUnderstandingService queryUnderstanding,
        IEmbeddingService embeddings,
        IOpenSearchService openSearch,
        ChatServiceRouter chatRouter,
        ILogger<GeneralSearchService> logger)
    {
        _queryUnderstanding = queryUnderstanding;
        _embeddings = embeddings;
        _openSearch = openSearch;
        _chatRouter = chatRouter;
        _logger = logger;
    }

    public async Task<GeneralChatResponse> AnswerAsync(GeneralChatRequest request, CancellationToken ct = default)
    {
        var chatService = _chatRouter.Resolve(request.ChatProvider);

        var interpreted = await _queryUnderstanding.InterpretAsync(request.Message, request.History, chatService, ct);
        _logger.LogInformation(
    """
    ===== Interpreted Query =====
    SearchText : {SearchText}
    Status     : {Status}
    Department : {Department}
    Category   : {Category}
    Priority   : {Priority}
    SourceType : {SourceType}
    EntityName : {EntityName}
    =============================
    """,
    interpreted.SearchText,
    interpreted.Status,
    interpreted.Department,
    interpreted.Category,
    interpreted.Priority,
    interpreted.SourceType,
    interpreted.EntityName);
        var filters = new SearchFilters
        {
            SourceType = interpreted.SourceType,
            Status = ApplyManualOverride(request, "status", interpreted.Status),
            Department = ApplyManualOverride(request, "department", interpreted.Department),
            Category = ApplyManualOverride(request, "category", interpreted.Category),
            Priority = ApplyManualOverride(request, "priority", interpreted.Priority),
            EntityName = interpreted.EntityName,
            DateFrom = interpreted.DateFrom,
            DateTo = interpreted.DateTo
        };

        float[]? embedding = null;
        try { embedding = await _embeddings.EmbedAsync(interpreted.SearchText, ct); }
        catch (Exception ex) { _logger.LogWarning(ex, "تعذر توليد متجه الاستعلام - سيُكتفى بالبحث النصي BM25."); }

        var searchResult = await _openSearch.HybridSearchAsync(
            interpreted.SearchText, embedding, filters, request.Page, request.PageSize, ct);

        var results = searchResult.Hits.Select(ToResultItem).ToList();

        var answer = await ComposeAnswerAsync(chatService, request.Message, searchResult, ct);

        return new GeneralChatResponse
        {
            Answer = answer,
            Total = searchResult.Total,
            Results = results,
            Aggregations = searchResult.Aggregations,
            InterpretedQuery = interpreted
        };
    }

    private static string? ApplyManualOverride(GeneralChatRequest request, string key, string? inferred)
        => request.ManualFilters != null && request.ManualFilters.TryGetValue(key, out var v) && !string.IsNullOrWhiteSpace(v)
            ? v
            : inferred;

    private static SearchResultItem ToResultItem((ArchiveRecord Record, double Score) hit)
    {
        var r = hit.Record;
        return new SearchResultItem
        {
            Id = r.Id,
            SourceType = r.SourceType,
            Number = r.Number,
            Title = r.Title,
            Snippet = BuildSnippet(r),
            Department = r.Department,
            Status = r.Status,
            Priority = r.Priority,
            Category = r.Category,
            PrimaryDate = r.PrimaryDate,
            Score = Math.Round(hit.Score, 4)
        };
    }

    private static string? BuildSnippet(ArchiveRecord r)
    {
        var text = r.Summary ?? r.Content;
        if (string.IsNullOrWhiteSpace(text)) return null;
        return text.Length <= 220 ? text : text[..220] + "…";
    }

    private async Task<string> ComposeAnswerAsync(IChatService chatService, string userMessage, HybridSearchResult result, CancellationToken ct)
    {
        var topResults = result.Hits.Take(8).Select(h => new
        {
            h.Record.SourceType,
            h.Record.Number,
            h.Record.Title,
            h.Record.Status,
            h.Record.Department,
            h.Record.PrimaryDate
        });

        var context = JsonSerializer.Serialize(new
        {
            total = result.Total,
            byStatus = result.Aggregations.ByStatus,
            byDepartment = result.Aggregations.ByDepartment,
            bySourceType = result.Aggregations.BySourceType,
            topResults
        }, JsonDefaults.CamelCase);

        var systemPrompt = """
        أنت مساعد ذكي داخل نظام أرشفة إلكتروني. لديك نتائج بحث فعلية (بصيغة JSON) استُخرجت
        من قاعدة بيانات المؤسسة عبر OpenSearch. مهمتك: صياغة إجابة عربية موجزة واحترافية
        لسؤال المستخدم بالاعتماد فقط على هذه البيانات (لا تخترع أرقاماً أو تفاصيل غير موجودة).
        اذكر الإجمالي والتوزيع حسب الحالة/القسم عند الحاجة بأسلوب نقطي مختصر، وأشر إلى إمكانية
        عرض التفاصيل الكاملة في قائمة النتائج أسفل الإجابة. لا تُخرج JSON أو Markdown ثقيل،
        فقرة أو نقاط قصيرة فقط.
        """;

        var messages = new List<ChatMessage>
        {
            new("system", systemPrompt),
            new("user", $"سؤال المستخدم: {userMessage}\n\nبيانات النتائج (JSON):\n{context}")
        };

        try
        {
            return await chatService.CompleteAsync(messages, ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "تعذر توليد إجابة نصية من النموذج اللغوي - سيتم عرض ملخص أساسي بدلاً منها.");
            return $"تم العثور على {result.Total} نتيجة مطابقة. يمكنك استعراض التفاصيل والفلاتر والتوزيعات أدناه.";
        }
    }
}
