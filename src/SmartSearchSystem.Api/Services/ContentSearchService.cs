using System.Text.RegularExpressions;
using SmartSearchSystem.Api.Models;

namespace SmartSearchSystem.Api.Services;

public interface IContentSearchService
{
    Task<ContentChatResponse> AnswerAsync(ContentChatRequest request, CancellationToken ct = default);
}

/// <summary>
/// "البحث في محتوى المعاملة": يحدد السجل المقصود (من رقم صريح أو من نص السؤال)، ثم يجيب
/// عن سؤال المستخدم اعتماداً حصرياً على محتوى ذلك السجل (نمط RAG مبسّط لسجل واحد)،
/// ويعرض بجانبه سجلات ذات صلة عبر تشابه المتجهات الدلالية (bge-m3).
/// </summary>
public partial class ContentSearchService : IContentSearchService
{
    private readonly IOpenSearchService _openSearch;
    private readonly IEmbeddingService _embeddings;
    private readonly ChatServiceRouter _chatRouter;
    private readonly ILogger<ContentSearchService> _logger;

    [GeneratedRegex(@"\d{2,4}\s*/\s*\d{2,6}")]
    private static partial Regex RecordNumberRegex();

    public ContentSearchService(
        IOpenSearchService openSearch,
        IEmbeddingService embeddings,
        ChatServiceRouter chatRouter,
        ILogger<ContentSearchService> logger)
    {
        _openSearch = openSearch;
        _embeddings = embeddings;
        _chatRouter = chatRouter;
        _logger = logger;
    }

    public async Task<ContentChatResponse> AnswerAsync(ContentChatRequest request, CancellationToken ct = default)
    {
        var chatService = _chatRouter.Resolve(request.ChatProvider);

        // 1) رقم صريح من الحقل المخصص، أو مُستخرَج من نص السؤال بنمط "٢٠٢٤/١٤٥٦"
        var number = request.RecordNumber?.Trim();
        if (string.IsNullOrWhiteSpace(number))
        {
            var match = RecordNumberRegex().Match(request.Message);
            number = match.Success ? match.Value.Replace(" ", "") : null;
        }

        ArchiveRecord? record = null;
        var numberWasProvided = !string.IsNullOrWhiteSpace(number);
        var autoResolvedFromContent = false;

        if (numberWasProvided)
            record = await _openSearch.GetByNumberAsync(number!, ct);

        // 2) لا يوجد رقم (أو الرقم المذكور غير موجود فعلياً) -> حدّد السجل من وصف/محتوى السؤال
        //    نفسه عبر البحث الهجين (BM25 + kNN دلالي)، لمن لا يتذكر الرقم لكنه يتذكر تفاصيل.
        if (record == null)
        {
            var (resolved, candidateHits) = await ResolveByContentAsync(request.Message, ct);

            if (resolved != null)
            {
                record = resolved;
                autoResolvedFromContent = true;
            }
            else if (candidateHits.Count > 0)
            {
                // النتائج متقاربة ولا يمكن الجزم بأيها المقصود -> اطلب من المستخدم التحديد
                return new ContentChatResponse
                {
                    Answer = "وجدت أكثر من سجل قد يطابق ما تصفه. الرجاء اختيار السجل المقصود من " +
                             "القائمة أدناه لأتابع الإجابة بدقة على سؤالك.",
                    Candidates = candidateHits.Select(ToResultItem).ToList()
                };
            }
            else
            {
                return new ContentChatResponse
                {
                    Answer = numberWasProvided
                        ? $"لم يتم العثور على أي سجل يحمل الرقم {number}، ولم أجد كذلك سجلاً " +
                          "مطابقاً لوصف سؤالك. تأكد من الرقم أو أضف تفاصيل أخرى من المحتوى."
                        : "لم أجد أي سجل مطابق لما تصفه. حاول ذكر كلمات أو تفاصيل أخرى من " +
                          "محتوى المعاملة/الوثيقة، أو رقمها إن كان متوفراً لديك."
                };
            }
        }

        var related = new List<SearchResultItem>();
        if (record.Embedding is { Length: > 0 })
        {
            var relatedHits = await _openSearch.FindRelatedAsync(record.Embedding, record.Id, 6, ct);
            related = relatedHits.Select(h => new SearchResultItem
            {
                Id = h.Record.Id,
                SourceType = h.Record.SourceType,
                Number = h.Record.Number,
                Title = h.Record.Title,
                Snippet = h.Record.Summary ?? Truncate(h.Record.Content),
                Department = h.Record.Department,
                Status = h.Record.Status,
                PrimaryDate = h.Record.PrimaryDate,
                Score = Math.Round(h.Score, 4)
            }).ToList();
        }

        var answer = await ComposeAnswerAsync(chatService, request.Message, request.History, record, ct);
        if (autoResolvedFromContent)
            answer = $"🔎 حدّدت السجل رقم {record.Number} ({record.Title}) بناءً على وصفك.\n\n{answer}";

        return new ContentChatResponse
        {
            Answer = answer,
            RelatedResults = related,
            AutoResolvedFromContent = autoResolvedFromContent,
            Record = new ArchiveRecordSummary
            {
                Number = record.Number,
                Title = record.Title,
                SourceType = record.SourceType,
                Department = record.Department,
                Sender = record.Sender,
                Receiver = record.Receiver,
                Status = record.Status,
                LastNote = record.LastNote,
                AttachmentsCount = record.AttachmentsCount,
                PrimaryDate = record.PrimaryDate,
                SecondaryDate = record.SecondaryDate
            }
        };
    }

    private async Task<string> ComposeAnswerAsync(
        IChatService chatService, string userMessage, List<ChatTurn>? history, ArchiveRecord record, CancellationToken ct)
    {
        var contextBlock = $"""
        رقم السجل: {record.Number}
        النوع: {record.SourceType}
        العنوان/الموضوع: {record.Title}
        الملخص: {record.Summary}
        الجهة/القسم: {record.Department}
        المرسل: {record.Sender}
        المستقبل: {record.Receiver}
        الحالة: {record.Status}
        تاريخ الإنشاء/الاستلام: {record.PrimaryDate:yyyy-MM-dd}
        تاريخ آخر تحديث/استحقاق: {record.SecondaryDate:yyyy-MM-dd}
        عدد المرفقات: {record.AttachmentsCount}
        الكلمات المفتاحية: {record.Keywords}
        --- المحتوى الكامل ---
        {Truncate(record.Content, 6000)}
        """;

        var systemPrompt = """
        أنت مساعد ذكي داخل نظام أرشفة، ومهمتك الإجابة عن سؤال المستخدم بالاعتماد حصراً على
        محتوى السجل (المعاملة/المستند/المراسلة) المرفق أدناه. إن لم تكن الإجابة موجودة صراحةً
        في المحتوى، وضّح ذلك بدلاً من الاختلاق. أجب بالعربية الفصحى، بإيجاز ووضوح.
        """;

        var messages = new List<ChatMessage> { new("system", systemPrompt) };
        if (history != null)
            foreach (var h in history.TakeLast(6))
                messages.Add(new ChatMessage(h.Role, h.Content));
        messages.Add(new ChatMessage("user", $"محتوى السجل:\n{contextBlock}\n\nسؤال المستخدم: {userMessage}"));

        try
        {
            return await chatService.CompleteAsync(messages, ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "تعذر توليد إجابة من النموذج اللغوي لسجل {Number}.", record.Number);
            return $"تعذّر الاتصال بالنموذج اللغوي حالياً. ملخص السجل {record.Number}: {record.Summary ?? record.Title}";
        }
    }

    /// <summary>
    /// يحاول تحديد السجل المقصود اعتماداً فقط على وصف/محتوى سؤال المستخدم (بلا رقم)، عبر بحث
    /// هجين (BM25 + kNN) غير مقيَّد بأي فلاتر. إن كانت أفضل نتيجة متفوقة بوضوح على ما يليها
    /// (أو كانت النتيجة الوحيدة) يُعاد السجل مباشرةً؛ وإلا تُعاد قائمة المرشحين ليختار المستخدم.
    /// </summary>
    private async Task<(ArchiveRecord? Resolved, List<(ArchiveRecord Record, double Score)> Candidates)> ResolveByContentAsync(
        string message, CancellationToken ct)
    {
        float[]? embedding = null;
        try { embedding = await _embeddings.EmbedAsync(message, ct); }
        catch (Exception ex) { _logger.LogWarning(ex, "تعذر توليد متجه الاستعلام لتحديد السجل من وصف المحتوى."); }

        var result = await _openSearch.HybridSearchAsync(message, embedding, new SearchFilters(), 1, 5, ct);
        if (result.Hits.Count == 0) return (null, new());
        if (result.Hits.Count == 1) return (result.Hits[0].Record, result.Hits);

        var top = result.Hits[0];
        var second = result.Hits[1];
        // ثقة كافية لاختيار النتيجة الأولى تلقائياً: تتفوق بوضوح (٤٠٪ فأكثر) على ثاني أقرب نتيجة.
        var confident = second.Score <= 0 || top.Score >= second.Score * 1.4;

        return confident ? (top.Record, result.Hits) : (null, result.Hits);
    }

    private static SearchResultItem ToResultItem((ArchiveRecord Record, double Score) hit)
    {
        var r = hit.Record;
        return new SearchResultItem
        {
            Id = r.Id,
            SourceType = r.SourceType,
            Number = r.Number,
            Title = r.Title,
            Snippet = r.Summary ?? Truncate(r.Content, 200),
            Department = r.Department,
            Status = r.Status,
            PrimaryDate = r.PrimaryDate,
            Score = Math.Round(hit.Score, 4)
        };
    }

    private static string? Truncate(string? text, int max = 300)
        => string.IsNullOrEmpty(text) ? text : (text.Length <= max ? text : text[..max] + "…");
}
