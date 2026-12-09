using SmartSearchSystem.Api.Models;
using SmartSearchSystem.Api.Services;

var builder = WebApplication.CreateBuilder(args);

// ---------------------------------------------------------------
// الإعدادات (Options) المرتبطة بأقسام appsettings.json
// ---------------------------------------------------------------
builder.Services.Configure<OpenSearchOptions>(builder.Configuration.GetSection("OpenSearch"));
builder.Services.Configure<OllamaOptions>(builder.Configuration.GetSection("Ollama"));
builder.Services.Configure<OpenRouterOptions>(builder.Configuration.GetSection("OpenRouter"));
builder.Services.Configure<LlmOptions>(builder.Configuration.GetSection("Llm"));

// ---------------------------------------------------------------
// خدمات البنية التحتية
// ---------------------------------------------------------------
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.AddCors(opt => opt.AddPolicy("AllowAll", p => p
    .AllowAnyOrigin().AllowAnyMethod().AllowAnyHeader()));

// ---------------------------------------------------------------
// SQL Server + OpenSearch
// ---------------------------------------------------------------
builder.Services.AddSingleton<ISqlArchiveRepository, SqlArchiveRepository>();
builder.Services.AddSingleton<IOpenSearchService, OpenSearchService>();
builder.Services.AddSingleton<IIndexingService, IndexingService>();

// ---------------------------------------------------------------
// التضمين الدلالي (Embeddings) عبر Ollama - نموذج bge-m3
// ---------------------------------------------------------------
builder.Services.AddHttpClient<IEmbeddingService, OllamaEmbeddingService>();

// ---------------------------------------------------------------
// محركات الدردشة: OpenRouter (سحابي) وOllama (محلي) - كلاهما مسجَّل كـ IChatService
// ويتم اختيار أحدهما عبر ChatServiceRouter حسب الإعداد الافتراضي أو تفضيل الطلب.
// ---------------------------------------------------------------
builder.Services.AddHttpClient<OpenRouterChatService>();
builder.Services.AddHttpClient<OllamaChatService>();
builder.Services.AddTransient<IChatService>(sp => sp.GetRequiredService<OpenRouterChatService>());
builder.Services.AddTransient<IChatService>(sp => sp.GetRequiredService<OllamaChatService>());
builder.Services.AddSingleton<ChatServiceRouter>();

// ---------------------------------------------------------------
// خدمات منطق البحث
// ---------------------------------------------------------------
builder.Services.AddSingleton<IQueryUnderstandingService, QueryUnderstandingService>();
builder.Services.AddSingleton<IGeneralSearchService, GeneralSearchService>();
builder.Services.AddSingleton<IContentSearchService, ContentSearchService>();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseCors("AllowAll");

// خدمة الواجهة الأمامية التجريبية (HTML/CSS/JS) من wwwroot مباشرة
app.UseDefaultFiles();
app.UseStaticFiles();

app.MapControllers();

app.Run();
