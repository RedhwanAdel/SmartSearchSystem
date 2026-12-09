namespace SmartSearchSystem.Api.Services;

public record ChatMessage(string Role, string Content); // system | user | assistant

public interface IChatService
{
    /// <summary>اسم المزود كما يُستخدم في التوجيه (ChatProvider) - "OpenRouter" أو "Ollama".</summary>
    string ProviderName { get; }

    /// <summary>
    /// طلب إكمال محادثة عادي (نص حر) - يُستخدم لصياغة الإجابة النهائية للمستخدم.
    /// </summary>
    Task<string> CompleteAsync(IEnumerable<ChatMessage> messages, CancellationToken ct = default);

    /// <summary>
    /// طلب إكمال محادثة مع إجبار الإخراج على أن يكون JSON صالح - يُستخدم لاستخلاص نية
    /// البحث (فلاتر/كلمات مفتاحية) من سؤال المستخدم بصيغة قابلة للبرمجة.
    /// </summary>
    Task<string> CompleteJsonAsync(IEnumerable<ChatMessage> messages, CancellationToken ct = default);
}
