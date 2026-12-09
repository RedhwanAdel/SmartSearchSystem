using Microsoft.AspNetCore.Mvc;
using SmartSearchSystem.Api.Services;

namespace SmartSearchSystem.Api.Controllers;

[ApiController]
[Route("api/index")]
public class IndexController : ControllerBase
{
    private readonly IIndexingService _indexing;
    private readonly ILogger<IndexController> _logger;

    public IndexController(IIndexingService indexing, ILogger<IndexController> logger)
    {
        _indexing = indexing;
        _logger = logger;
    }

    /// <summary>
    /// يعيد بناء فهرس OpenSearch بالكامل من قاعدة بيانات SQL Server (يشمل توليد متجهات
    /// bge-m3 عبر Ollama لكل سجل). قد تستغرق العملية عدة دقائق حسب عدد السجلات.
    /// </summary>
    [HttpPost("rebuild")]
    public async Task<IActionResult> Rebuild(CancellationToken ct)
    {
        try
        {
            var progress = new Progress<string>(msg => _logger.LogInformation("{Msg}", msg));
            var summary = await _indexing.ReindexAllAsync(progress, ct);
            return Ok(summary);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "فشلت عملية إعادة بناء الفهرس.");
            return StatusCode(500, new { error = ex.Message });
        }
    }
}
