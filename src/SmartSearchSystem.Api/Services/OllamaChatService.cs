using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using SmartSearchSystem.Api.Models;

namespace SmartSearchSystem.Api.Services;

/// <summary>
/// يستدعي نموذج دردشة محلي عبر Ollama (بديل لـ OpenRouter عندما لا تتوفر شبكة/مفتاح API،
/// أو عند الرغبة بإبقاء البيانات بالكامل داخل البيئة المحلية).
/// مثال: `ollama pull qwen2.5:7b-instruct`
/// </summary>
public class OllamaChatService : IChatService
{
    private readonly HttpClient _http;
    private readonly OllamaOptions _options;
    private readonly ILogger<OllamaChatService> _logger;

    public string ProviderName => "Ollama";

    public OllamaChatService(HttpClient http, IOptions<OllamaOptions> options, ILogger<OllamaChatService> logger)
    {
        _http = http;
        _options = options.Value;
        _http.BaseAddress ??= new Uri(_options.BaseUrl);
        _logger = logger;
    }

    public Task<string> CompleteAsync(IEnumerable<ChatMessage> messages, CancellationToken ct = default)
        => SendAsync(messages,  false, ct);

    public Task<string> CompleteJsonAsync(IEnumerable<ChatMessage> messages, CancellationToken ct = default)
        => SendAsync(messages, true, ct);

    private async Task<string> SendAsync(IEnumerable<ChatMessage> messages, bool jsonMode, CancellationToken ct)
    {
        var body = new Dictionary<string, object?>
        {
            ["model"] = _options.ChatModel,
            ["messages"] = messages.Select(m => new { role = m.Role, content = m.Content }).ToArray(),
            ["stream"] = false,
        };
        if (jsonMode)
            body["format"] = "json";

        var response = await _http.PostAsync(
            "/api/chat",
            new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json"),
            ct);

        var json = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
        {
            _logger.LogError("خطأ من Ollama ({Status}): {Body}", response.StatusCode, json);
            throw new InvalidOperationException($"فشل استدعاء Ollama: {response.StatusCode}");
        }

        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.GetProperty("message").GetProperty("content").GetString() ?? "";
    }
}
