using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using SmartSearchSystem.Api.Models;

namespace SmartSearchSystem.Api.Services;

/// <summary>
/// يستدعي OpenRouter (https://openrouter.ai) للوصول إلى نماذج لغوية سحابية متعددة
/// عبر واجهة موحّدة متوافقة مع OpenAI Chat Completions.
/// </summary>
public class OpenRouterChatService : IChatService
{
    private readonly HttpClient _http;
    private readonly OpenRouterOptions _options;
    private readonly ILogger<OpenRouterChatService> _logger;

    public string ProviderName => "OpenRouter";

    public OpenRouterChatService(HttpClient http, IOptions<OpenRouterOptions> options, ILogger<OpenRouterChatService> logger)
    {
        _http = http;
        _options = options.Value;
        _http.BaseAddress ??= new Uri(_options.BaseUrl);
        if (!string.IsNullOrWhiteSpace(_options.ApiKey))
            _http.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _options.ApiKey);
        if (!_http.DefaultRequestHeaders.Contains("HTTP-Referer") && !string.IsNullOrWhiteSpace(_options.SiteUrl))
            _http.DefaultRequestHeaders.Add("HTTP-Referer", _options.SiteUrl);
        if (!_http.DefaultRequestHeaders.Contains("X-Title") && !string.IsNullOrWhiteSpace(_options.SiteName))
            _http.DefaultRequestHeaders.Add("X-Title", _options.SiteName);
        _logger = logger;
    }

    public Task<string> CompleteAsync(IEnumerable<ChatMessage> messages, CancellationToken ct = default)
        => SendAsync(messages,  false, ct);

    public Task<string> CompleteJsonAsync(IEnumerable<ChatMessage> messages, CancellationToken ct = default)
        => SendAsync(messages,  true, ct);

    private async Task<string> SendAsync(IEnumerable<ChatMessage> messages, bool jsonMode, CancellationToken ct)
    {
        var body = new Dictionary<string, object?>
        {
            ["model"] = _options.ChatModel,
            ["messages"] = messages.Select(m => new { role = m.Role, content = m.Content }).ToArray(),
            ["temperature"] = jsonMode ? 0.1 : 0.4,
        };
        if (jsonMode)
            body["response_format"] = new { type = "json_object" };
        Console.WriteLine("BaseAddress = " + _http.BaseAddress);

        var uri = new Uri(_http.BaseAddress!, "chat/completions");
        Console.WriteLine("Final URI = " + uri);
        var response = await _http.PostAsync(
            "chat/completions",
            new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json"),
            ct);

        var json = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"فشل استدعاء OpenRouter: {response.StatusCode}");
        }

        using var doc = JsonDocument.Parse(json);
        return doc.RootElement
            .GetProperty("choices")[0]
            .GetProperty("message")
            .GetProperty("content")
            .GetString() ?? "";
    }
}
