namespace SmartSearchSystem.Api.Models;

// ============ عناصر مشتركة ============

public record ChatTurn(string Role, string Content); // Role: "user" | "assistant"

public class SearchResultItem
{
    public string Id { get; set; } = default!;
    public string SourceType { get; set; } = default!;
    public string Number { get; set; } = default!;
    public string Title { get; set; } = default!;
    public string? Snippet { get; set; }
    public string? Department { get; set; }
    public string? Status { get; set; }
    public string? Priority { get; set; }
    public string? Category { get; set; }
    public DateTime? PrimaryDate { get; set; }
    public double Score { get; set; }
}

public class AggregationBucket
{
    public string Key { get; set; } = default!;
    public long Count { get; set; }
}

public class SearchAggregations
{
    public List<AggregationBucket> ByStatus { get; set; } = new();
    public List<AggregationBucket> ByDepartment { get; set; } = new();
    public List<AggregationBucket> BySourceType { get; set; } = new();
    public List<AggregationBucket> ByCategory { get; set; } = new();
    public List<AggregationBucket> ByPriority { get; set; } = new();
}

// ============ البحث العام (Chat) ============

public class GeneralChatRequest
{
    public string Message { get; set; } = default!;
    public List<ChatTurn>? History { get; set; }

    /// <summary>فلاتر يدوية اختيارية يفرضها المستخدم من الواجهة (فوق ما يستنتجه الذكاء الاصطناعي).</summary>
    public Dictionary<string, string>? ManualFilters { get; set; }

    /// <summary>"OpenRouter" أو "Ollama" - تجاوز اختياري لمزود الدردشة الافتراضي.</summary>
    public string? ChatProvider { get; set; }

    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
}

public class GeneralChatResponse
{
    public string Answer { get; set; } = default!;
    public long Total { get; set; }
    public List<SearchResultItem> Results { get; set; } = new();
    public SearchAggregations Aggregations { get; set; } = new();

    /// <summary>الاستعلام المُستنتج من قبل النموذج (للشفافية/التصحيح فقط).</summary>
    public object? InterpretedQuery { get; set; }
}

// ============ البحث في محتوى معاملة/سجل محدد (Chat) ============

public class ContentChatRequest
{
    /// <summary>رقم السجل (مثال: 2024/1456) - إن لم يُرسل، سيحاول النظام استخراجه من نص الرسالة.</summary>
    public string? RecordNumber { get; set; }

    public string Message { get; set; } = default!;
    public List<ChatTurn>? History { get; set; }
    public string? ChatProvider { get; set; }
}

public class ContentChatResponse
{
    public string Answer { get; set; } = default!;
    public ArchiveRecordSummary? Record { get; set; }
    public List<SearchResultItem> RelatedResults { get; set; } = new();
    public List<SearchResultItem>? Candidates { get; set; }
    public bool AutoResolvedFromContent { get; set; }
}

public class ArchiveRecordSummary
{
    public string Number { get; set; } = default!;
    public string Title { get; set; } = default!;
    public string SourceType { get; set; } = default!;
    public string? Department { get; set; }
    public string? Sender { get; set; }
    public string? Receiver { get; set; }
    public string? Status { get; set; }
    public string? LastNote { get; set; }
    public int? AttachmentsCount { get; set; }
    public DateTime? PrimaryDate { get; set; }
    public DateTime? SecondaryDate { get; set; }
}

// ============ نتيجة استنتاج الاستعلام من النموذج اللغوي ============

public class InterpretedQuery
{
    public string SearchText { get; set; } = "";
    public string? SourceType { get; set; }     // Document | Correspondence | Transaction
    public string? Status { get; set; }
    public string? Department { get; set; }
    public string? Category { get; set; }
    public string? Priority { get; set; }
    public string? EntityName { get; set; }      // اسم جهة (مرسل/مستقبل/جهة مرتبطة)
    public DateTime? DateFrom { get; set; }
    public DateTime? DateTo { get; set; }
}
