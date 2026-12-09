# نظام البحث الذكي (MVP) — ASP.NET Core 10 + OpenSearch + Ollama (bge-m3) + OpenRouter

مشروع تجريبي (MVP) لأرشيف مؤسسي ذكي، يوفر بحثاً هجيناً (نصي BM25 + دلالي kNN) عبر
OpenSearch، مبني فوق قاعدة بيانات SQL Server (الجداول: Documents / Correspondences /
Transactions التي تم توليدها مسبقاً بسكربت `generate_arabic_data.py`)، مع واجهة دردشة
بسيطة (HTML/CSS/JS) للتجربة، ونمطي بحث منفصلين:

1. **البحث العام** — سؤال حر عبر كل السجلات، مع استنتاج فلاتر (الحالة/القسم/النوع/الأولوية)
   تلقائياً بواسطة نموذج لغوي، وعرض تجميعات إحصائية (Aggregations) ورسوم بيانية.
2. **البحث في محتوى معاملة/مستند/مراسلة محددة** — إجابة على أسئلة حول سجل واحد فقط
   (RAG مبسّط)، مع عرض سجلات "ذات صلة" عبر تشابه المتجهات الدلالية.

> ⚠️ هذا مشروع MVP للتجربة والتطوير فوقه، وليس جاهزاً للإنتاج (لا مصادقة، لا HTTPS
> إلزامي، أمان OpenSearch معطّل افتراضياً في docker-compose المرفق لتبسيط التشغيل المحلي).

---

## 1) المكونات المطلوبة

| المكوّن | الغرض | كيفية التشغيل |
|---|---|---|
| .NET 10 SDK | تشغيل الـ API | https://dotnet.microsoft.com/download |
| SQL Server / LocalDB | قاعدة بيانات الأرشيف (من المحادثة السابقة) | سبق إنشاؤها عبر `generate_arabic_data.py` |
| OpenSearch 2.x (مع إضافة k-NN) | الفهرسة والبحث الهجين | `docker compose up -d` (الملف المرفق) |
| Ollama | تشغيل نموذج التضمين bge-m3 محلياً (وأيضاً كخيار للدردشة) | https://ollama.com |
| مفتاح OpenRouter (اختياري) | محرك الدردشة السحابي | https://openrouter.ai |

### تثبيت Ollama وسحب النماذج
```bash
ollama pull bge-m3                 # نموذج التضمين (Embeddings) - إلزامي
ollama pull qwen2.5:7b-instruct    # نموذج دردشة محلي (اختياري - إن رغبت باستخدام Ollama كمزود دردشة)
```

### تشغيل OpenSearch محلياً
```bash
docker compose up -d
# تحقق: افتح http://localhost:9200 في المتصفح
```

---

## 2) الإعداد

عدّل إعدادات الخدمة غير السرية في `src/SmartSearchSystem.Api/appsettings.json`. عيّن سلسلة الاتصال ومفتاح OpenRouter عبر متغيرات البيئة في جهازك:

```jsonc
"OpenSearch": { "Uri": "http://localhost:9200", ... }
"Ollama": { "BaseUrl": "http://localhost:11434", "EmbeddingModel": "bge-m3", ... }
"OpenRouter": { "ChatModel": "openai/gpt-4o-mini" }
"Llm": { "ChatProvider": "OpenRouter" }        // أو "Ollama" لاستخدام نموذج محلي فقط بلا إنترنت
```

يمكن أيضاً تجاوز أي قيمة عبر متغيرات البيئة (اصطلاح ASP.NET Core القياسي)، مثال:
```bash
export OpenRouter__ApiKey="YOUR_OPENROUTER_API_KEY"
export ConnectionStrings__ArchiveDb="YOUR_ARCHIVE_DATABASE_CONNECTION_STRING"
```

---

## 3) التشغيل

```bash
cd src/SmartSearchSystem.Api
dotnet restore
dotnet run
```

سيفتح المتصفح تلقائياً على `http://localhost:5080` (الواجهة التجريبية في `wwwroot`).
توثيق Swagger متاح على `http://localhost:5080/swagger` في وضع التطوير.

### الخطوة الأولى دائماً: بناء الفهرس
اضغط زر **"إعادة بناء الفهرس"** أعلى الواجهة، أو نفّذ:
```bash
curl -X POST http://localhost:5080/api/index/rebuild
```
تقرأ هذه العملية الجداول الثلاثة من SQL Server، تولّد متجه تضمين (1024 بُعد) لكل سجل عبر
Ollama/bge-m3، وتفهرسها بالدُفعات في OpenSearch. قد تستغرق عدة دقائق حسب عدد السجلات
وسرعة الجهاز (خصوصاً توليد المتجهات إن لم يوجد GPU).

---

## 4) بنية المشروع

```
src/SmartSearchSystem.Api/
  Controllers/
    SearchController.cs      → POST /api/search/general , POST /api/search/content
    IndexController.cs       → POST /api/index/rebuild
  Models/
    ArchiveRecord.cs         → النموذج الموحّد المخزَّن في فهرس OpenSearch
    Dtos.cs                  → طلبات/استجابات الـ API
    Options.cs                → إعدادات SQL/OpenSearch/Ollama/OpenRouter
  Services/
    SqlArchiveRepository.cs   → قراءة الجداول الثلاثة عبر Dapper
    OllamaEmbeddingService.cs → توليد متجهات bge-m3
    OpenRouterChatService.cs  → دردشة عبر OpenRouter
    OllamaChatService.cs      → دردشة محلية عبر Ollama
    ChatServiceRouter.cs      → يختار محرك الدردشة (OpenRouter/Ollama)
    OpenSearchService.cs      → إنشاء الفهرس، bulk indexing، البحث الهجين، aggregations
    IndexingService.cs        → خط أنابيب SQL → Embeddings → OpenSearch
    QueryUnderstandingService.cs → تحويل سؤال حر إلى فلاتر JSON عبر LLM
    GeneralSearchService.cs   → منطق "البحث العام"
    ContentSearchService.cs   → منطق "البحث في محتوى معاملة محددة" (RAG + Related)
  wwwroot/                    → واجهة الدردشة التجريبية (HTML/CSS/JS خام بدون بناء/bundler)
```

---

## 5) كيف يعمل البحث الهجين (Hybrid Search)؟

1. **فهم الاستعلام**: يُرسل سؤال المستخدم إلى النموذج اللغوي (OpenRouter أو Ollama) الذي
   يُعيد JSON منظم: نص البحث الأساسي + فلاتر مستنتَجة (الحالة، القسم، النوع، الأولوية،
   اسم جهة، فترة زمنية).
2. **بحث BM25**: استعلام `multi_match` عبر الحقول (`title`, `content`, `summary`,
   `keywords`, `number`) مع تحليل عربي (`analyzer: arabic`) + الفلاتر المستنتَجة، ومعه
   تُطلب التجميعات (`terms aggregation`) على الحالة/القسم/النوع/التصنيف/الأولوية بنفس الاستعلام.
3. **بحث kNN دلالي**: يُولَّد متجه تضمين لنص الاستعلام عبر bge-m3، ثم استعلام `knn` على
   حقل `embedding` (خوارزمية HNSW، محرك Lucene، `cosine similarity`) بنفس الفلاتر.
4. **الدمج (Hybrid re-ranking)**: تُطبَّع درجات القائمتين (Min-Max) وتُجمع بأوزان
   (٪55 نصي / ٪45 دلالي) للحصول على ترتيب نهائي واحد.
5. **الصياغة النهائية**: تُرسل النتائج + التجميعات إلى النموذج اللغوي لصياغة إجابة عربية
   موجزة (بدون اختلاق أرقام) تظهر في نافذة الدردشة، بينما تُعرض التفاصيل الكاملة والرسوم
   البيانية في اللوحة الجانبية.

بالنسبة لـ "بحث محتوى المعاملة": يُحدَّد السجل عبر رقمه (يدوياً أو مُستخرَجاً من السؤال
بنمط `NNNN/NNNN`)، ثم يُبنى سياق نصي من محتواه الكامل ويُرسل للنموذج اللغوي كمرجع حصري
للإجابة (RAG لسجل واحد)، مع استعلام `knn` إضافي (باستثناء السجل نفسه) لعرض "نتائج ذات صلة".

---

## 6) تبديل مزود الدردشة (OpenRouter ⇄ Ollama)

من القائمة المنسدلة أعلى واجهة الدردشة، أو عبر الحقل `chatProvider` في جسم الطلب
(`"OpenRouter"` أو `"Ollama"`). كلاهما مسجَّل كـ `IChatService` في حاوية DI، ويختار
`ChatServiceRouter` التنفيذ المناسب لحظياً بلا حاجة لإعادة تشغيل الخادم.

---

## 8) ملاحظة مهمة عن التحقق من البناء (Build)

تمت كتابة هذا المشروع بالكامل في بيئة لا تملك اتصالاً بـ NuGet.org ولا SDK لـ .NET، لذا لم
يُتحقق من نجاح `dotnet build` فعلياً هنا. المنطق والبنية العامة سليمة، لكن من المحتمل ظهور
أخطاء بناء بسيطة عند أول تشغيل لديك بسبب اختلافات طفيفة في توقيع دوال العميل منخفض المستوى
`OpenSearch.Net` بين الإصدارات (مثال: اسم أو ترتيب معامل `CancellationToken` في دوال مثل
`SearchAsync` / `BulkAsync` / `Indices.CreateAsync` داخل `OpenSearchService.cs`). إن واجهت
خطأ من هذا النوع:

1. احذف الوسيط المسمّى `ctx: ct` واستبدله بالموضع الصحيح كما يقترحه الـ IntelliSense/رسالة الخطأ.
2. أو استخدم إصداراً محدداً من الحزمة بدل `2.*` في الـ csproj (مثال: `2.7.0`) لتثبيت واجهة برمجية معروفة.

باقي المشروع (النماذج، الخدمات، الـ Controllers، الواجهة الأمامية) لا يعتمد على أي حزمة
خارجية معقدة التوقيع، ويُتوقع أن يُبنى دون تعديل.

---

## 9) قيود معروفة في هذا الـ MVP (نقاط تحسين مستقبلية)

- لا يوجد جدول ملاحظات/سجل تاريخي منفصل في قاعدة البيانات؛ حقل "آخر ملاحظة" يُستخرج
  تلقائياً كآخر جملة من نص المحتوى لأغراض العرض فقط.
- الفهرسة حالياً "كاملة" (Full reindex) فقط عبر زر واحد؛ يمكن لاحقاً إضافة فهرسة تزايدية
  (Incremental) اعتماداً على `ModifiedDate`/CDC من SQL Server.
- الدمج الهجين (BM25 + kNN) يتم يدوياً في طبقة التطبيق؛ إن كانت نسخة OpenSearch لديك تدعم
  إضافة Neural Search / Search Pipelines يمكن الانتقال لاستعلام `hybrid` أصلي داخل
  OpenSearch نفسه لتحسين الأداء عند حجم بيانات أكبر.
- لا توجد صفحات فعلية لبقية عناصر القائمة الجانبية (المراسلات، الوارد، الصادر...)؛ هي
  عناصر واجهة تجريبية فقط لمحاكاة الشكل العام للنظام.
- لا مصادقة/تفويض (Auth) مُفعّلة - أضِفها قبل أي استخدام خارج بيئة التطوير المحلية.
