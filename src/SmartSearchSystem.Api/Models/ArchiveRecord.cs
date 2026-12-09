namespace SmartSearchSystem.Api.Models;

/// <summary>
/// نموذج موحّد يُخزَّن في فهرس OpenSearch الواحد "archive_records"، ويُشتق من
/// الجداول الثلاثة (Documents / Correspondences / Transactions) في قاعدة البيانات.
/// توحيد الفهرس يسهّل "البحث العام" عبر جميع الأنواع، بينما يبقى SourceType
/// وRawId متاحين للرجوع إلى السجل الأصلي في SQL عند الحاجة.
/// </summary>
public class ArchiveRecord
{
    // معرّف فريد داخل فهرس OpenSearch = "{SourceType}-{RawId}"
    public string Id { get; set; } = default!;

    public int RawId { get; set; }

    /// <summary>Document | Correspondence | Transaction</summary>
    public string SourceType { get; set; } = default!;

    /// <summary>DocumentNumber / ReferenceNumber / TransactionNumber</summary>
    public string Number { get; set; } = default!;

    /// <summary>Title / Subject / Subject</summary>
    public string Title { get; set; } = default!;

    public string? Summary { get; set; }

    /// <summary>Content / Body / Description</summary>
    public string? Content { get; set; }

    public string? DocumentType { get; set; }

    public string? Department { get; set; }

    /// <summary>Author / CurrentEmployee</summary>
    public string? Employee { get; set; }

    public string? Status { get; set; }

    public string? Priority { get; set; }

    public string? Category { get; set; }

    public string? SecurityLevel { get; set; }

    public string? Language { get; set; }

    // خاص بالمراسلات
    public string? Direction { get; set; }
    public string? Sender { get; set; }
    public string? Receiver { get; set; }
    public int? AttachmentsCount { get; set; }

    // خاص بالمعاملات
    public string? WorkflowStep { get; set; }
    public decimal? Amount { get; set; }

    // خاص بالوثائق
    public int? Pages { get; set; }
    public int? FileSizeKB { get; set; }

    /// <summary>CreatedDate / ReceivedDate / StartedDate</summary>
    public DateTime? PrimaryDate { get; set; }

    /// <summary>ModifiedDate / DueDate / CompletedDate</summary>
    public DateTime? SecondaryDate { get; set; }

    public string? Tags { get; set; }

    public string? Keywords { get; set; }

    /// <summary>
    /// آخر ملاحظة يتم استخلاصها تلقائياً من المحتوى (لأغراض العرض في هذا الـ MVP
    /// فقط، لعدم وجود جدول ملاحظات/سجل زمني منفصل في قاعدة البيانات الحالية).
    /// </summary>
    public string? LastNote { get; set; }

    /// <summary>متجه التضمين (Embedding) الناتج عن نموذج bge-m3 عبر Ollama - 1024 بُعد.</summary>
    public float[]? Embedding { get; set; }
}
