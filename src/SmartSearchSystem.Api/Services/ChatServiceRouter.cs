using Microsoft.Extensions.Options;
using SmartSearchSystem.Api.Models;

namespace SmartSearchSystem.Api.Services;

/// <summary>
/// يختار محرك الدردشة المناسب (OpenRouter أو Ollama) بناءً على الإعداد الافتراضي في
/// appsettings، مع إمكانية تجاوزه لكل طلب من الواجهة الأمامية عبر الحقل chatProvider.
/// </summary>
public class ChatServiceRouter
{
    private readonly IEnumerable<IChatService> _services;
    private readonly LlmOptions _options;

    public ChatServiceRouter(IEnumerable<IChatService> services, IOptions<LlmOptions> options)
    {
        _services = services;
        _options = options.Value;
    }

    public IChatService Resolve(string? requestedProvider = null)
    {
        var providerName = string.IsNullOrWhiteSpace(requestedProvider) ? _options.ChatProvider : requestedProvider;
        var match = _services.FirstOrDefault(s => string.Equals(s.ProviderName, providerName, StringComparison.OrdinalIgnoreCase));
        return match ?? _services.First();
    }
}
