using Microsoft.AspNetCore.Mvc;
using SmartSearchSystem.Api.Models;
using SmartSearchSystem.Api.Services;

namespace SmartSearchSystem.Api.Controllers;

[ApiController]
[Route("api/search")]
public class SearchController : ControllerBase
{
    private readonly IGeneralSearchService _generalSearch;
    private readonly IContentSearchService _contentSearch;

    public SearchController(IGeneralSearchService generalSearch, IContentSearchService contentSearch)
    {
        _generalSearch = generalSearch;
        _contentSearch = contentSearch;
    }

    /// <summary>البحث العام: سؤال حر عبر جميع أنواع السجلات، مع فلاتر وتجميعات مستنتَجة تلقائياً.</summary>
    [HttpPost("general")]
    public async Task<ActionResult<GeneralChatResponse>> General([FromBody] GeneralChatRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Message))
            return BadRequest("الرسالة مطلوبة.");

        var response = await _generalSearch.AnswerAsync(request, ct);
        return Ok(response);
    }

    /// <summary>البحث في محتوى معاملة/مستند/مراسلة محددة (RAG على سجل واحد) + سجلات ذات صلة.</summary>
    [HttpPost("content")]
    public async Task<ActionResult<ContentChatResponse>> Content([FromBody] ContentChatRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Message))
            return BadRequest("الرسالة مطلوبة.");

        var response = await _contentSearch.AnswerAsync(request, ct);
        return Ok(response);
    }
}
