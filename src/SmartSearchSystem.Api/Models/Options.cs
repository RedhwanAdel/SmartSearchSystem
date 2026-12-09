namespace SmartSearchSystem.Api.Models;

public class OpenSearchOptions
{
    public string Uri { get; set; } = "http://localhost:9200";
    public string? Username { get; set; }
    public string? Password { get; set; }
    public string IndexName { get; set; } = "archive_records";
    public int EmbeddingDimensions { get; set; } = 1024;
}

public class OllamaOptions
{
    public string BaseUrl { get; set; } = "http://localhost:11434";
    public string EmbeddingModel { get; set; } = "bge-m3";
    public string ChatModel { get; set; } = "qwen2.5:7b-instruct";
}

public class OpenRouterOptions
{
    public string BaseUrl { get; set; } = "https://openrouter.ai/api/v1";
    public string ApiKey { get; set; } = "";
    public string ChatModel { get; set; } = "openai/gpt-4o-mini";
    public string SiteUrl { get; set; } = "http://localhost:5000";
    public string SiteName { get; set; } = "Smart Archive Search";
}

public class LlmOptions
{
    /// <summary>
    /// "OpenRouter" أو "Ollama" - يحدد أي محرك دردشة يُستخدم افتراضياً.
    /// يمكن للواجهة الأمامية تجاوزه لكل طلب عبر الحقل chatProvider.
    /// </summary>
    public string ChatProvider { get; set; } = "OpenRouter";
    public int MaxContextChars { get; set; } = 6000;
}
