using System.Text.Json;
using SmartSearchSystem.Api.Models;

namespace SmartSearchSystem.Api.Services;

public interface IQueryUnderstandingService
{
    Task<InterpretedQuery> InterpretAsync(string userMessage, List<ChatTurn>? history, IChatService chatService, CancellationToken ct = default);
}

/// <summary>
/// يستخدم النموذج اللغوي (عبر IChatService) لتحويل سؤال المستخدم الحر بالعربية إلى
/// كائن JSON منظم يحدد نص البحث والفلاتر (الحالة، القسم، النوع، الأولوية، الجهة، التاريخ).
/// يُشبه أسلوب "function calling" المبسّط دون الاعتماد على ميزة خاصة بمزوّد معين،
/// مما يجعله متوافقاً مع كل من OpenRouter وOllama.
/// </summary>
public class QueryUnderstandingService : IQueryUnderstandingService
{
    private const string SystemPrompt = """
    أنت محرك تحليل استعلامات لنظام أرشفة ذكي. مهمتك الوحيدة هي قراءة سؤال المستخدم
    (بالعربية عادةً) واستخراج معايير البحث منه بصيغة JSON فقط، دون أي نص إضافي.

    الحقول المطلوبة في الإخراج:
    {
      "searchText": "الكلمات المفتاحية الأساسية للبحث النصي/الدلالي (اترك فارغاً إن لم تكن هناك كلمات محددة)",
      "sourceType": "Document" | null,
      "status": "قيد المراجعة" | "مؤرشف" | "منشور" | "مسودة" | "ملغي" | "معتمد" | null,
      "department": "اسم القسم/الإدارة إن ورد، أو null",
      "category": "التصنيف/المجال إن ورد (تعليم، صحة، مالية...)، أو null",
      "priority": "الأولوية إن وردت، أو null",
      "entityName": "اسم جهة/شركة/شخص مرتبط بالسجل إن ورد، أو null",
      "dateFrom": "YYYY-MM-DD أو null",
      "dateTo": "YYYY-MM-DD أو null"
    }

    قواعد:
    - إن لم يُذكر نوع محدد (وثيقة/مراسلة/معاملة) اترك sourceType = null (بحث عبر الجميع).
    - استنتج dateFrom/dateTo من عبارات مثل "الشهر الماضي" أو "هذا العام" بأفضل تقدير ممكن، وإلا اتركها null.
    - أعد JSON صالح فقط دون أي شرح أو Markdown.
    """;

    public async Task<InterpretedQuery> InterpretAsync(
        string userMessage, List<ChatTurn>? history, IChatService chatService, CancellationToken ct = default)
    {
        var messages = new List<ChatMessage> { new("system", SystemPrompt) };
        if (history != null)
            foreach (var h in history.TakeLast(6))
                messages.Add(new ChatMessage(h.Role, h.Content));
        messages.Add(new ChatMessage("user", userMessage));

        try
        {
            var json = await chatService.CompleteJsonAsync(messages, ct);
            Console.WriteLine("========== LLM JSON ==========");
            Console.WriteLine(json);
            Console.WriteLine("==============================");
            var parsed = JsonSerializer.Deserialize<RawInterpretedQuery>(json, JsonDefaults.CamelCase);
            if (parsed == null) return Fallback(userMessage);

            return new InterpretedQuery
            {
                SearchText = string.IsNullOrWhiteSpace(parsed.SearchText) ? userMessage : parsed.SearchText,
                SourceType = NormalizeSourceType(parsed.SourceType),
                Status = parsed.Status,
                Department = parsed.Department,
                Category = parsed.Category,
                Priority = parsed.Priority,
                EntityName = parsed.EntityName,
                DateFrom = TryParseDate(parsed.DateFrom),
                DateTo = TryParseDate(parsed.DateTo)
            };
        }
        catch
        {
            // في حال تعذّر تحليل النموذج للـ JSON، نستخدم نص السؤال كاملاً كبحث نصي بلا فلاتر.
            return Fallback(userMessage);
        }
    }

    private static InterpretedQuery Fallback(string userMessage) => new() { SearchText = userMessage };

    private static string? NormalizeSourceType(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        return value.Trim().ToLowerInvariant() switch
        {
            "document" or "documents" or "وثيقة" or "وثائق" => "Document",
            "correspondence" or "correspondences" or "مراسلة" or "مراسلات" => "Correspondence",
            "transaction" or "transactions" or "معاملة" or "معاملات" => "Transaction",
            _ => null
        };
    }

    private static DateTime? TryParseDate(string? value) =>
        !string.IsNullOrWhiteSpace(value) && DateTime.TryParse(value, out var d) ? d : null;

    private class RawInterpretedQuery
    {
        public string? SearchText { get; set; }
        public string? SourceType { get; set; }
        public string? Status { get; set; }
        public string? Department { get; set; }
        public string? Category { get; set; }
        public string? Priority { get; set; }
        public string? EntityName { get; set; }
        public string? DateFrom { get; set; }
        public string? DateTo { get; set; }
    }
}
