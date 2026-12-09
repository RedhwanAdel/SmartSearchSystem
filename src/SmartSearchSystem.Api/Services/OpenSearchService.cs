using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;
using OpenSearch.Net;
using SmartSearchSystem.Api.Models;

namespace SmartSearchSystem.Api.Services;

/// <summary>
/// طبقة الوصول إلى OpenSearch: إنشاء الفهرس والتعيين (Mapping)، الفهرسة بالدُفعات (Bulk)،
/// والبحث الهجين (Hybrid) الذي يجمع بين بحث BM25 النصي التقليدي وبحث kNN الدلالي
/// (باستخدام متجهات bge-m3) مع دعم الفلاتر والتجميعات (Aggregations).
///
/// نستخدم العميل منخفض المستوى (OpenSearch.Net) للتحكم الكامل بصيغة استعلامات JSON،
/// لأن بعض الميزات (حقل knn_vector، استعلام knn) خاصة بـ OpenSearch وليست دائماً
/// مُمثَّلة بشكل كامل في العملاء عاليي المستوى.
/// </summary>
public class OpenSearchService : IOpenSearchService
{
    private readonly OpenSearchLowLevelClient _client;
    private readonly OpenSearchOptions _options;
    private readonly ILogger<OpenSearchService> _logger;

    public OpenSearchService(IOptions<OpenSearchOptions> options, ILogger<OpenSearchService> logger)
    {
        _options = options.Value;
        _logger = logger;

        var pool = new SingleNodeConnectionPool(new Uri(_options.Uri));
        var config = new ConnectionConfiguration(pool)
            .RequestTimeout(TimeSpan.FromSeconds(30))
            .ServerCertificateValidationCallback((o, cert, chain, errors) => true); // بيئة تطوير محلية

        if (!string.IsNullOrWhiteSpace(_options.Username))
            config = config.BasicAuthentication(_options.Username, _options.Password);

        _client = new OpenSearchLowLevelClient(config);
    }

    // ============================================================
    // إنشاء الفهرس والتعيين (Mapping)
    // ============================================================

    public async Task EnsureIndexAsync(CancellationToken ct = default)
    {
        var exists = await _client.Indices.ExistsAsync<StringResponse>(_options.IndexName, ctx: ct);
        if (exists.HttpStatusCode == 200)
        {
            _logger.LogInformation("الفهرس {Index} موجود مسبقاً.", _options.IndexName);
            return;
        }

        var mapping = BuildIndexMappingJson(_options.EmbeddingDimensions);
        var response = await _client.Indices.CreateAsync<StringResponse>(_options.IndexName, PostData.String(mapping), ctx: ct);

        if (!response.Success)
        {
            _logger.LogError("فشل إنشاء الفهرس: {Body}", response.Body);
            throw new InvalidOperationException($"تعذر إنشاء فهرس OpenSearch: {response.Body}");
        }

        _logger.LogInformation("تم إنشاء الفهرس {Index} بنجاح.", _options.IndexName);
    }

    private static string BuildIndexMappingJson(int dims) => $$"""
    {
      "settings": {
        "index": {
          "knn": true,
          "number_of_shards": 1,
          "number_of_replicas": 0
        },
        "analysis": {
          "analyzer": {
            "arabic_custom": { "type": "arabic" }
          }
        }
      },
      "mappings": {
        "properties": {
          "id":             { "type": "keyword" },
          "rawId":          { "type": "integer" },
          "sourceType":     { "type": "keyword" },
          "number":         { "type": "keyword" },
          "title":          { "type": "text", "analyzer": "arabic_custom", "fields": { "keyword": { "type": "keyword" } } },
          "summary":        { "type": "text", "analyzer": "arabic_custom" },
          "content":        { "type": "text", "analyzer": "arabic_custom" },
          "documentType":   { "type": "keyword" },
          "department":     { "type": "text", "analyzer": "arabic_custom", "fields": { "keyword": { "type": "keyword" } } },
          "employee":       { "type": "text", "analyzer": "arabic_custom", "fields": { "keyword": { "type": "keyword" } } },
          "status":         { "type": "text", "analyzer": "arabic_custom", "fields": { "keyword": { "type": "keyword" } } },
          "priority":       { "type": "text", "analyzer": "arabic_custom", "fields": { "keyword": { "type": "keyword" } } },
          "category":       { "type": "text", "analyzer": "arabic_custom", "fields": { "keyword": { "type": "keyword" } } },
          "securityLevel":  { "type": "keyword" },
          "language":       { "type": "keyword" },
          "direction":      { "type": "keyword" },
          "sender":         { "type": "text", "analyzer": "arabic_custom", "fields": { "keyword": { "type": "keyword" } } },
          "receiver":       { "type": "text", "analyzer": "arabic_custom", "fields": { "keyword": { "type": "keyword" } } },
          "attachmentsCount": { "type": "integer" },
          "workflowStep":   { "type": "keyword" },
          "amount":         { "type": "double" },
          "pages":          { "type": "integer" },
          "fileSizeKB":     { "type": "integer" },
          "primaryDate":    { "type": "date" },
          "secondaryDate":  { "type": "date" },
          "tags":           { "type": "text", "analyzer": "arabic_custom" },
          "keywords":       { "type": "text", "analyzer": "arabic_custom" },
          "lastNote":       { "type": "text", "analyzer": "arabic_custom" },
          "embedding": {
            "type": "knn_vector",
            "dimension": {{dims}},
            "method": {
              "name": "hnsw",
              "engine": "lucene",
              "space_type": "cosinesimil",
              "parameters": { "ef_construction": 128, "m": 16 }
            }
          }
        }
      }
    }
    """;

    // ============================================================
    // الفهرسة بالدُفعات (Bulk)
    // ============================================================

    public async Task IndexBulkAsync(IEnumerable<ArchiveRecord> records, CancellationToken ct = default)
    {
        var sb = new StringBuilder();
        foreach (var record in records)
        {
            var action = JsonSerializer.Serialize(new { index = new { _index = _options.IndexName, _id = record.Id } });
            var doc = JsonSerializer.Serialize(record, JsonDefaults.CamelCase);
            sb.Append(action).Append('\n');
            sb.Append(doc).Append('\n');
        }

        if (sb.Length == 0) return;

        var response = await _client.BulkAsync<StringResponse>(PostData.String(sb.ToString()), ctx: ct);
        if (!response.Success)
        {
            _logger.LogError("فشل استدعاء Bulk API: {Body}", response.Body);
            throw new InvalidOperationException("فشلت عملية الفهرسة بالدُفعات في OpenSearch.");
        }

        using var doc2 = JsonDocument.Parse(response.Body);
        if (doc2.RootElement.TryGetProperty("errors", out var errEl) && errEl.GetBoolean())
        {
            _logger.LogWarning("بعض عناصر الدفعة فشلت أثناء الفهرسة. راجع الاستجابة الكاملة للتفاصيل.");
        }
    }

    // ============================================================
    // البحث الهجين (BM25 + kNN)
    // ============================================================

    public async Task<HybridSearchResult> HybridSearchAsync(
        string queryText,
        float[]? queryEmbedding,
        SearchFilters filters,
        int page,
        int pageSize,
        CancellationToken ct = default)
    {
        const int candidatePoolSize = 100; // نجلب أفضل 100 من كل محرك ثم ندمج ونعيد الترتيب محلياً
        var filterClauses = BuildFilterClauses(filters);

        // ---- 1) استعلام BM25 النصي التقليدي (مع الفلاتر والتجميعات) ----
        var bm25Query = new JsonObject
        {
            ["from"] = 0,
            ["size"] = candidatePoolSize,
            ["_source"] = new JsonObject { ["excludes"] = new JsonArray("embedding") },
            ["query"] = new JsonObject
            {
                ["bool"] = new JsonObject
                {
                    ["filter"] = filterClauses,
                    ["must"] = string.IsNullOrWhiteSpace(queryText)
                        ? new JsonArray(new JsonObject { ["match_all"] = new JsonObject() })
                        : new JsonArray(new JsonObject
                        {
                            ["multi_match"] = new JsonObject
                            {
                                ["query"] = queryText,
                                ["fields"] = new JsonArray("number^4", "title^3", "summary^2", "keywords^2", "content", "tags"),
                                ["type"] = "best_fields",
                                ["fuzziness"] = "AUTO"
                            }
                        })
                }
            },
            ["aggs"] = new JsonObject
            {
                ["by_status"] = new JsonObject { ["terms"] = new JsonObject { ["field"] = "status.keyword", ["size"] = 15 } },
                ["by_department"] = new JsonObject { ["terms"] = new JsonObject { ["field"] = "department.keyword", ["size"] = 15 } },
                ["by_sourceType"] = new JsonObject { ["terms"] = new JsonObject { ["field"] = "sourceType", ["size"] = 10 } },
                ["by_category"] = new JsonObject { ["terms"] = new JsonObject { ["field"] = "category.keyword", ["size"] = 15 } },
                ["by_priority"] = new JsonObject { ["terms"] = new JsonObject { ["field"] = "priority.keyword", ["size"] = 10 } },
            }
        };
        _logger.LogInformation(
    "===== OpenSearch Query =====\n{Query}",
    bm25Query.ToJsonString(new JsonSerializerOptions
    {
        WriteIndented = true
    }));
        var bm25Response = await _client.SearchAsync<StringResponse>(_options.IndexName, PostData.String(bm25Query.ToJsonString()), ctx: ct);
        if (!bm25Response.Success)
        {
            _logger.LogError("فشل استعلام البحث النصي: {Body}", bm25Response.Body);
            throw new InvalidOperationException("فشل استعلام البحث في OpenSearch.");
        }

        using var bm25Doc = JsonDocument.Parse(bm25Response.Body);
        var bm25Root = bm25Doc.RootElement;
        long total = bm25Root.GetProperty("hits").GetProperty("total").GetProperty("value").GetInt64();
        var bm25Hits = ParseHits(bm25Root.GetProperty("hits").GetProperty("hits"));
        var aggregations = ParseAggregations(bm25Root.TryGetProperty("aggregations", out var aggsEl) ? aggsEl : default);

        // ---- 2) استعلام kNN الدلالي (اختياري - يتطلب توفر متجه للاستعلام) ----
        Dictionary<string, (ArchiveRecord Record, double Score)> knnHits = new();
        if (queryEmbedding is { Length: > 0 })
        {
            var knnQuery = new JsonObject
            {
                ["size"] = candidatePoolSize,
                ["_source"] = new JsonObject { ["excludes"] = new JsonArray("embedding") },
                ["query"] = new JsonObject
                {
                    ["bool"] = new JsonObject
                    {
                        ["filter"] = filterClauses.DeepClone(), // ⬅ الإصلاح هنا
                        ["must"] = new JsonArray(new JsonObject
                        {
                            ["knn"] = new JsonObject
                            {
                                ["embedding"] = new JsonObject
                                {
                                    ["vector"] = new JsonArray(queryEmbedding.Select(f => (JsonNode)f).ToArray()),
                                    ["k"] = candidatePoolSize
                                }
                            }
                        })
                    }
                }
            };
            var knnResponse = await _client.SearchAsync<StringResponse>(_options.IndexName, PostData.String(knnQuery.ToJsonString()), ctx: ct);
            if (knnResponse.Success)
            {
                using var knnDoc = JsonDocument.Parse(knnResponse.Body);
                var list = ParseHits(knnDoc.RootElement.GetProperty("hits").GetProperty("hits"));
                foreach (var (rec, score) in list)
                    knnHits[rec.Id] = (rec, score);
            }
            else
            {
                _logger.LogWarning("فشل استعلام kNN (سيُكتفى بنتائج البحث النصي فقط): {Body}", knnResponse.Body);
            }
        }

        // ---- 3) دمج النتائج (Hybrid re-ranking) ----
        var merged = MergeAndRank(bm25Hits, knnHits.Values.ToList());
        var paged = merged.Skip((page - 1) * pageSize).Take(pageSize).ToList();

        return new HybridSearchResult
        {
            Total = total,
            Hits = paged,
            Aggregations = aggregations
        };
    }

    // ============================================================
    // جلب سجل عبر رقمه (يشمل متجه Embedding - يُستخدم في وضع "بحث المحتوى")
    // ============================================================

    public async Task<ArchiveRecord?> GetByNumberAsync(string number, CancellationToken ct = default)
    {
        var query = new JsonObject
        {
            ["size"] = 1,
            ["query"] = new JsonObject
            {
                ["bool"] = new JsonObject
                {
                    ["filter"] = new JsonArray(new JsonObject { ["term"] = new JsonObject { ["number"] = number } })
                }
            }
        };

        var response = await _client.SearchAsync<StringResponse>(_options.IndexName, PostData.String(query.ToJsonString()), ctx: ct);
        if (!response.Success) return null;

        using var doc = JsonDocument.Parse(response.Body);
        var hits = ParseHits(doc.RootElement.GetProperty("hits").GetProperty("hits"));
        return hits.FirstOrDefault().Record;
    }

    // ============================================================
    // السجلات ذات الصلة (More-Like-This عبر تشابه المتجهات)
    // ============================================================

    public async Task<List<(ArchiveRecord Record, double Score)>> FindRelatedAsync(
        float[] embedding, string excludeId, int size = 6, CancellationToken ct = default)
    {
        var query = new JsonObject
        {
            ["size"] = size + 1,
            ["_source"] = new JsonObject { ["excludes"] = new JsonArray("embedding") },
            ["query"] = new JsonObject
            {
                ["bool"] = new JsonObject
                {
                    ["must"] = new JsonArray(new JsonObject
                    {
                        ["knn"] = new JsonObject
                        {
                            ["embedding"] = new JsonObject
                            {
                                ["vector"] = new JsonArray(embedding.Select(f => (JsonNode)f).ToArray()),
                                ["k"] = size + 1
                            }
                        }
                    }),
                    ["must_not"] = new JsonArray(new JsonObject { ["ids"] = new JsonObject { ["values"] = new JsonArray(excludeId) } })
                }
            }
        };

        var response = await _client.SearchAsync<StringResponse>(_options.IndexName, PostData.String(query.ToJsonString()), ctx: ct);
        if (!response.Success) return new();

        using var doc = JsonDocument.Parse(response.Body);
        return ParseHits(doc.RootElement.GetProperty("hits").GetProperty("hits")).Take(size).ToList();
    }

    // ============================================================
    // دوال مساعدة
    // ============================================================

    private static JsonArray BuildFilterClauses(SearchFilters f)
    {
        var clauses = new JsonArray();

        if (!string.IsNullOrWhiteSpace(f.SourceType))
            clauses.Add(new JsonObject { ["term"] = new JsonObject { ["sourceType"] = f.SourceType } });

        if (!string.IsNullOrWhiteSpace(f.Status))
            clauses.Add(new JsonObject { ["term"] = new JsonObject { ["status.keyword"] = f.Status } });

        if (!string.IsNullOrWhiteSpace(f.Department))
            clauses.Add(new JsonObject { ["match"] = new JsonObject { ["department"] = f.Department } });

        if (!string.IsNullOrWhiteSpace(f.Category))
            clauses.Add(new JsonObject { ["term"] = new JsonObject { ["category.keyword"] = f.Category } });

        if (!string.IsNullOrWhiteSpace(f.Priority))
            clauses.Add(new JsonObject { ["term"] = new JsonObject { ["priority.keyword"] = f.Priority } });

        if (!string.IsNullOrWhiteSpace(f.EntityName))
        {
            clauses.Add(new JsonObject
            {
                ["bool"] = new JsonObject
                {
                    ["should"] = new JsonArray(
                        new JsonObject { ["match"] = new JsonObject { ["sender"] = f.EntityName } },
                        new JsonObject { ["match"] = new JsonObject { ["receiver"] = f.EntityName } },
                        new JsonObject { ["match"] = new JsonObject { ["title"] = f.EntityName } },
                        new JsonObject { ["match"] = new JsonObject { ["content"] = f.EntityName } }
                    ),
                    ["minimum_should_match"] = 1
                }
            });
        }

        if (f.DateFrom.HasValue || f.DateTo.HasValue)
        {
            var range = new JsonObject();
            if (f.DateFrom.HasValue) range["gte"] = f.DateFrom.Value.ToString("yyyy-MM-dd");
            if (f.DateTo.HasValue) range["lte"] = f.DateTo.Value.ToString("yyyy-MM-dd");
            clauses.Add(new JsonObject { ["range"] = new JsonObject { ["primaryDate"] = range } });
        }

        return clauses;
    }

    private static List<(ArchiveRecord Record, double Score)> ParseHits(JsonElement hitsArray)
    {
        var list = new List<(ArchiveRecord, double)>();
        foreach (var hit in hitsArray.EnumerateArray())
        {
            var source = hit.GetProperty("_source");
            var record = JsonSerializer.Deserialize<ArchiveRecord>(source.GetRawText(), JsonDefaults.CamelCase);
            var score = hit.TryGetProperty("_score", out var s) && s.ValueKind == JsonValueKind.Number ? s.GetDouble() : 0d;
            if (record != null) list.Add((record, score));
        }
        return list;
    }

    private static SearchAggregations ParseAggregations(JsonElement aggsEl)
    {
        var result = new SearchAggregations();
        if (aggsEl.ValueKind != JsonValueKind.Object) return result;

        List<AggregationBucket> ReadBuckets(string name)
        {
            var buckets = new List<AggregationBucket>();
            if (aggsEl.TryGetProperty(name, out var aggEl) && aggEl.TryGetProperty("buckets", out var bucketsEl))
            {
                foreach (var b in bucketsEl.EnumerateArray())
                    buckets.Add(new AggregationBucket { Key = b.GetProperty("key").GetString() ?? "", Count = b.GetProperty("doc_count").GetInt64() });
            }
            return buckets;
        }

        result.ByStatus = ReadBuckets("by_status");
        result.ByDepartment = ReadBuckets("by_department");
        result.BySourceType = ReadBuckets("by_sourceType");
        result.ByCategory = ReadBuckets("by_category");
        result.ByPriority = ReadBuckets("by_priority");
        return result;
    }

    /// <summary>
    /// دمج نتائج BM25 وkNN عبر تطبيع الدرجات (Min-Max) لكل قائمة على حدة ثم جمعها بأوزان
    /// (0.55 نصي / 0.45 دلالي) - وزن مبدئي مناسب لـ MVP، قابل للتعديل لاحقاً حسب الحاجة.
    /// </summary>
    private static List<(ArchiveRecord Record, double Score)> MergeAndRank(
        List<(ArchiveRecord Record, double Score)> bm25,
        List<(ArchiveRecord Record, double Score)> knn)
    {
        const double bm25Weight = 0.55;
        const double knnWeight = 0.45;

        double bm25Max = bm25.Count > 0 ? bm25.Max(x => x.Score) : 0;
        double bm25Min = bm25.Count > 0 ? bm25.Min(x => x.Score) : 0;
        double knnMax = knn.Count > 0 ? knn.Max(x => x.Score) : 0;
        double knnMin = knn.Count > 0 ? knn.Min(x => x.Score) : 0;

        double Norm(double v, double min, double max) => max - min < 1e-9 ? (max > 0 ? 1 : 0) : (v - min) / (max - min);

        var combined = new Dictionary<string, (ArchiveRecord Record, double Score)>();

        foreach (var (rec, score) in bm25)
        {
            var norm = Norm(score, bm25Min, bm25Max) * bm25Weight;
            combined[rec.Id] = (rec, norm);
        }

        foreach (var (rec, score) in knn)
        {
            var norm = Norm(score, knnMin, knnMax) * knnWeight;
            if (combined.TryGetValue(rec.Id, out var existing))
                combined[rec.Id] = (rec, existing.Score + norm);
            else
                combined[rec.Id] = (rec, norm);
        }

        return combined.Values.OrderByDescending(x => x.Score).ToList();
    }
}
