using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using SmartSearchSystem.Api.Models;

namespace SmartSearchSystem.Api.Services;

/// <summary>
/// يستدعي خادم Ollama المحلي لتوليد متجهات التضمين (Embeddings) باستخدام نموذج bge-m3.
/// تأكد من تشغيل: `ollama pull bge-m3` ثم أن خدمة Ollama تعمل على المنفذ الافتراضي 11434.
/// </summary>
public class OllamaEmbeddingService : IEmbeddingService
{
    private readonly HttpClient _http;
    private readonly OllamaOptions _options;
    private readonly ILogger<OllamaEmbeddingService> _logger;

    public OllamaEmbeddingService(HttpClient http, IOptions<OllamaOptions> options, ILogger<OllamaEmbeddingService> logger)
    {
        _http = http;
        _options = options.Value;
        _http.BaseAddress ??= new Uri(_options.BaseUrl);
        _logger = logger;
    }

    public async Task<float[]> EmbedAsync(string text, CancellationToken ct = default)
    {
        var payload = new
        {
            model = _options.EmbeddingModel,
            input = Truncate(text)
        };

        var response = await _http.PostAsync(
            "/api/embed",
            new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json"),
            ct);

        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadAsStringAsync(ct);
        using var doc = JsonDocument.Parse(json);

        // واجهة /api/embed الحديثة في Ollama تُعيد "embeddings": [[...]]
        if (doc.RootElement.TryGetProperty("embeddings", out var embeddingsEl) &&
            embeddingsEl.ValueKind == JsonValueKind.Array && embeddingsEl.GetArrayLength() > 0)
        {
            return embeddingsEl[0].EnumerateArray().Select(x => x.GetSingle()).ToArray();
        }

        // توافقية مع الواجهة القديمة /api/embeddings -> "embedding": [...]
        if (doc.RootElement.TryGetProperty("embedding", out var embeddingEl))
        {
            return embeddingEl.EnumerateArray().Select(x => x.GetSingle()).ToArray();
        }

        throw new InvalidOperationException("لم يتم العثور على متجه التضمين في استجابة Ollama.");
    }

    public async Task<List<float[]>> EmbedBatchAsync(IEnumerable<string> texts, CancellationToken ct = default)
    {
        // Ollama /api/embed يدعم إرسال دفعة نصوص عبر input كمصفوفة، لكن للتبسيط والموثوقية
        // في هذا الـ MVP نُرسلها بشكل متتابع (يمكن تحسينها لاحقاً بالتوازي أو batching حقيقي).
        var results = new List<float[]>();
        foreach (var text in texts)
        {
            ct.ThrowIfCancellationRequested();
            results.Add(await EmbedAsync(text, ct));
        }
        return results;
    }

    private static string Truncate(string text, int maxChars = 8000)
        => string.IsNullOrEmpty(text) ? "" : (text.Length <= maxChars ? text : text[..maxChars]);
}
