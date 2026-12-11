using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace NamanganXalqiBot;

public sealed class SourceScraper
{
    private readonly HttpClient _http;

    private static readonly string[] ChustKeywords =
    [
        "чуст", "chust", "варзик", "varzik", "олмос", "olmos", "каркидон", "karkidon",
        "ғова", "g'ova", "g‘ova", "ахча", "axcha", "бибиона", "bibiona", "сарой", "баймақ",
        "тинчлик", "мирзаобод", "янги ҳаёт", "янги хаёт", "янги ўзбекистон", "шаян", "хисорак", "ғовасой",
        "мавлоно лутфулло", "mavlono lutfullo"
    ];

    private static readonly string[] LocalKeywords =
    [
        "чуст", "chust", "наманган", "namangan", "поп", "pop tumani", "косонсой", "kosonsoy",
        "тўрақўрғон", "to'raqo'rg'on", "to‘raqo‘rg‘on", "чортоқ", "chortoq", "уйчи", "uychi",
        "учқўрғон", "uchqo'rg'on", "uchqo‘rg‘on", "мингбулоқ", "mingbuloq", "норин", "norin",
        "янгиқўрғон", "yangiqo'rg'on", "yangiqo‘rg‘on", "давлатобод", "davlatobod", "қамчиқ", "qamchiq",
        "варзик", "олмос", "каркидон", "ғова", "бибиона", "метан", "metan"
    ];

    private static readonly string[] UrgentKeywords =
    [
        "узилиш", "uzilish", "вақтинча тўхтатил", "vaqtincha to'xtatil", "vaqtincha to‘xtatil",
        "ўчирил", "o'chiril", "o‘chiril", "авария", "avariya", "таъмирлаш ишлари", "ta'mirlash ishlari",
        "огоҳлантириш", "ogohlantirish", "диққат", "diqqat", "тезкор", "tezkor",
        "метан", "metan", "заправка", "zapravka", "газ балон", "gaz balon", "суюлтирилган газ", "suyultirilgan gaz",
        "ичимлик суви", "ichimlik suvi", "куз-қиш", "kuz-qish", "kuz-qiş", "сизиб чиқ", "sizib chiq",
        "электр энергия", "elektr energiya", "табиий газ", "tabiiy gaz", "ёнғин", "yong'in",
        "сел", "шамол", "совуқ", "қор", "йўл ёпил", "yo'l yopil", "қамчиқ", "qamchiq", "йтҳ", "yth",
        "запрет", "мусофир", "автотранспорт", "оформление", "навбаҳор", "navbahor", "лайфҳак", "фойдали"
    ];

    private static readonly string[] RestorationKeywords =
    [
        "қайта тиклан", "qayta tiklan", "бартараф этил", "bartaraf etil",
        "таъминоти тиклан", "ta'minoti tiklan", "ta’minoti tiklan",
        "қайта ёқил", "qayta yoqil", "босқичма-босқич тиклан", "bosqichma-bosqich"
    ];

    private static readonly string[] BudgetOrRepairKeywords =
    [
        "миллиард", "milliard", "миллион сўм", "million so'm", "million so‘m",
        "маблағ", "mablag'", "mablag‘", "ажратил", "ajratil", "бюджет", "byudjet",
        "опен бюджет", "open budget", "openbudget", "ташаббусли бюджет", "tashabbusli byudjet",
        "асфальт", "asfalt", "қурилиш", "qurilish", "таъмирлан", "ta'mirlan", "ta’mirlan",
        "реконструкция", "rekonstruksiya", "ободонлаштириш", "obodonlashtirish", "лойиҳа", "loyiha", "йўл таъмир"
    ];

    private static readonly string[] PoliticalProtocolKeywords =
    [
        "ордени", "ordeni", "орден ", "orden ", "давлат мукофот", "davlat mukofot", "медал", "medal",
        "таъсис этилди", "ta'sis etildi", "ta’sis etildi", "ўрқ–", "ўрқ-", "o'rq-", "o‘rq-",
        "парламент", "parlament", "сенат", "senat", "қонунчилик палатаси", "qonunchilik palatasi",
        "вакиллар палатаси", "vakillar palatasi", "спикер", "spiker", "фракция", "fraksiya",
        "партия", "partiya", "депутат", "deputat", "сайлов", "saylov",
        "элчи", "elchi", "ишонч ёрлиғи", "ishonch yorlig", "дипломат", "diplomat",
        "расмий ташриф", "rasmiy tashrif", "давлат ташрифи", "davlat tashrifi", "амалий ташриф", "amaliy tashrif",
        "саммит", "sammit", "йигирматалик", "g20", "делегация", "delegatsiya", "меморандум", "memorandum",
        "телефон орқали мулоқот", "telefon orqali muloqot", "табрик телеграмма", "tabrik telegramma",
        "ҳамдардлик билдир", "hamdardlik bildir", "қутлади", "qutladi", "номига", "nomiga",
        "трамп", "tramp", "жапаров", "japarov", "путин", "putin", "эрдоған", "erdog", "тоқаев", "toqayev",
        "алиев", "aliyev", "рахмон", "rahmon", "си цзиньпин", "лукашенко", "бмт", "шҳт", "мдҳ", "тдт",
        "халқаро форум", "xalqaro forum", "халқаро анжуман", "xalqaro anjuman",
        "президент шавкат мирзиёев", "prezidenti shavkat mirziyoyev", "президенти шавкат мирзиёев",
        "шавкат мирзиёев", "shavkat mirziyoyev", "давлатимиз раҳбари", "davlatimiz rahbari",
        "вазирлар маҳкамаси", "vazirlar mahkamasi", "сессияси", "sessiyasi", "фракцияси"
    ];

    private static readonly string[] EverydayLifeImpactKeywords =
    [
        "green card", "грин карта", "грин-карта", "dv-202", "dv202", "виза", "viza", "миграция", "migratsiya", "патент", "patent", "мусофир", "musofir",
        "опен бюджет", "open budget", "openbudget", "ташаббусли бюджет", "tashabbusli byudjet",
        "пенсия", "pensiya", "нафақа", "nafaqa", "ойлик", "oylik", "маош", "maosh", "иш ҳақи", "ish haqi",
        "дам олиш куни", "dam olish kuni", "таътил", "ta'til", "ta’til", "янги йил", "yangi yil", "рамазон", "ramazon", "ҳайит", "hayit",
        "тариф", "tarif", "электр", "elektr", "свет", "svet", "табиий газ", "tabiiy gaz", "суюлтирилган газ", "метан", "metan", "бензин", "benzin", "аи-80", "ai-80",
        "ичимлик суви", "ichimlik suvi", "узилиш", "uzilish", "авария", "avariya",
        "об-ҳаво", "ob-havo", "қор", "ёмғир", "сел", "шамол", "совуқ", "иссиқ", "зилзила", "zilzila", "ер силкиниш", "yer silkinish",
        "жарима", "jarima", "радар", "radar", "йўл ҳаракати", "yo'l harakati", "йтҳ", "yth", "қамчиқ", "qamchiq", "тонировка", "tonirovka",
        "растаможка", "rastamojka", "божхона", "bojxona", "утилизация", "utilizatsiya", "uzauto", "chevrolet", "byd",
        "нарх", "narx", "бозор", "bozor", "доллар", "dollar", "олтин", "oltin", "биткоин", "bitcoin",
        "мактаб", "maktab", "боғча", "bog'cha", "имтиҳон", "imtihon", "дтм", "dtm", "грант", "grant", "контракт", "kontrakt", "стипендия", "stipendiya",
        "субсидия", "subsidiya", "кредит", "kredit", "ипотека", "ipoteka", "солиқ", "soliq",
        "паспорт", "pasport", "шифохона", "shifoxona", "тез ёрдам", "tez yordam", "грипп", "вирус",
        "иш ўрни", "ish o'rni", "вакансия", "ярмарка", "yarmarka", "асфальт", "asfalt", "қурилиш", "qurilish",
        "уй-жой", "uy-joy", "автобус", "поезд", "авиарейс", "aviareys", "чипта", "chipta",
        "сенсация", "sensatsiya", "фавқулодда", "favqulodda", "рекорд", "rekord", "жаҳон чемпиони", "jahon chempioni",
        "олимпиада", "olimpiada", "футбол", "futbol", "терма жамоа", "terma jamoa", "навбаҳор", "navbahor",
        "синдоров", "sindorov", "хусанов", "husanov", "шомуродов", "shomurodov", "абдусатторов", "abdusattorov",
        "қуёш тутилиш", "ой тутилиш", "сунъий интеллект", "sun'iy intellekt", "telegram", "телеграм", "whatsapp", "instagram", "apple", "tesla"
    ];

    private static readonly string[] HighPriorityEventKeywords =
    [
        "green card", "грин карта", "грин-карта", "dv-202", "опен бюджет", "open budget", "openbudget", "ташаббусли бюджет",
        "сенсация", "sensatsiya", "зилзила", "zilzila", "жаҳон чемпиони", "jahon chempioni", "рекорд", "rekord",
        "фавқулодда", "favqulodda", "дам олиш куни", "dam olish kuni", "таътил", "ta'til", "пенсия", "pensiya", "тариф", "tarif"
    ];

    private static readonly HashSet<string> TopicStopWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "va", "bilan", "uchun", "ham", "bu", "shu", "o'sha", "esa", "deb", "kabi", "orqali", "haqida", "bo'yicha", "boyicha",
        "hamda", "lekin", "ammo", "yoki", "agar", "chunki", "barcha", "har", "bir", "ikki", "uch", "yangi", "katta", "kichik",
        "tumani", "tumanida", "tumaniga", "tuman", "viloyati", "viloyatida", "viloyat", "shahri", "shahrida", "shahar",
        "respublikasi", "respublika", "ozbekiston", "o'zbekiston", "namangan", "chust", "mahalla", "mahallasi", "mahallasida",
        "xabar", "xabarlar", "rasmiy", "malumot", "ma'lumot", "yil", "yili", "yilda", "yilgi", "kun", "kuni", "kunlari",
        "bugun", "ertaga", "kecha", "soat", "dekabr", "noyabr", "oktabr", "yanvar", "fevral", "mart", "aprel", "iyun", "iyul", "avgust", "sentabr",
        "qilindi", "etildi", "boldi", "bo'ldi", "berildi", "otkazildi", "o'tkazildi", "boshlandi", "tashkil", "ishlari",
        "tomonidan", "doirasida", "asosida", "natijasida", "sababli", "munosabati", "davom", "etmoqda", "qilinmoqda",
        "davlat", "qonun", "qonuni", "qaror", "qarori", "prezident", "prezidenti", "hokimligi", "hokimi", "boshqarmasi",
        "для", "что", "это", "как", "или", "при", "так", "уже", "все", "его", "она", "они", "был", "было", "будет", "после"
    };

    private static readonly string[] AdIndicators =
    [
        "#reklama", "#реклама", "reklama huquqi", "реклама ҳуқуқи", "реклама асосида",
        "чегирма", "chegirma", "акция", "aksiya", "скидк", "промокод", "promokod",
        "муддатли тўлов", "muddatli to'lov", "muddatli to‘lov", "бошланғич тўлов",
        "умра зиёрати", "umra ziyorati", "umra safari", "умра сафари",
        "буюртма бериш", "buyurtma berish", "нархи:", "narxi:", "сотиб олинг", "sotib oling",
        "каналимизга қўшилинг", "kanalimizga qo'shiling", "instagram.com/", "t.me/+",
        "наманган ҳақиқати", "наманганская правда", "e-gazeta", "нашрдан чиқди", "выпуск газеты",
        "сўровнома", "so'rovnoma", "sörovnoma"
    ];

    private static readonly string[] StripLineIndicators =
    [
        "обуна бўлинг", "obuna bo'ling", "obuna bo‘ling", "аъзо бўлинг", "a'zo bo'ling",
        "расмий саҳифалар", "rasmiy sahifalar", "бизни кузатинг", "bizni kuzating",
        "ижтимоий тармоқ", "ijtimoiy tarmoq", "батафсил танишинг:", "batafsil tanishing:",
        "telegram |", "instagram |", "facebook |", "youtube |", "веб-сайт", "web-sayt",
        "каналига уланиш", "kanaliga ulanish", "боғланиш учун", "реклама учун", "reklama uchun",
        "мурожаат учун", "murojaat uchun", "бизнинг канал", "bizning kanal",
        "эътиборингиз марказида", "e'tiboringiz markazida", "намангандаги ҳар бир воқеа",
        "чустликлар канали", "chustliklar kanali", "батафсил 👉", "batafsil 👉", "батафсил👇", "батафсил 👇",
        "яқинларга ҳам улашинг", "yaqinlarga ham ulashing",
        "манзил: https://t.me", "👉 https://t.me", "👇 https://t.me", "📲 @"
    ];

    public SourceScraper()
    {
        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(14) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/126.0.0.0 Safari/537.36");
        _http.DefaultRequestHeaders.AcceptLanguage.ParseAdd("uz,ru;q=0.9,en;q=0.8");
    }

    public async Task<List<ScrapedPost>> FetchAllSourcesAsync(IEnumerable<SourceDef> sources, CancellationToken ct = default)
    {
        var enabled = sources.Where(s => s.Enabled).ToList();
        var bag = new System.Collections.Concurrent.ConcurrentBag<ScrapedPost>();
        using var gate = new SemaphoreSlim(6, 6);

        var tasks = enabled.Select(async src =>
        {
            await gate.WaitAsync(ct);
            try
            {
                if (src.Type == "telegram_web")
                {
                    var items = await FetchTelegramWebAsync(src, ct);
                    foreach (var it in items) bag.Add(it);
                }
                else if (src.Type == "rss")
                {
                    var items = await FetchRssAsync(src, ct);
                    foreach (var it in items) bag.Add(it);
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[SCRAPE WARN] {src.Id}: {ex.Message}");
            }
            finally
            {
                gate.Release();
            }
        });

        await Task.WhenAll(tasks);
        return bag.ToList();
    }

    public async Task<List<ScrapedPost>> FetchTelegramWebAsync(SourceDef src, CancellationToken ct = default)
    {
        var url = $"https://t.me/s/{src.Username}";
        var html = await _http.GetStringAsync(url, ct);
        var posts = new List<ScrapedPost>();

        var blocks = html.Split("class=\"tgme_widget_message_wrap", StringSplitOptions.RemoveEmptyEntries);
        for (int i = 1; i < blocks.Length; i++)
        {
            var block = blocks[i];

            var postMatch = Regex.Match(block, @"data-post=""([^""]+)""");
            if (!postMatch.Success) continue;
            var dataPost = postMatch.Groups[1].Value;

            DateTimeOffset publishedAt = DateTimeOffset.UtcNow;
            var timeMatch = Regex.Match(block, @"<time[^>]*datetime=""([^""]+)""");
            if (timeMatch.Success && DateTimeOffset.TryParse(timeMatch.Groups[1].Value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsedTime))
            {
                publishedAt = parsedTime;
            }

            if ((DateTimeOffset.UtcNow - publishedAt).TotalHours > 36)
                continue;

            var rawTextHtml = ExtractMessageTextDiv(block);
            var rawText = string.IsNullOrWhiteSpace(rawTextHtml) ? "" : HtmlToPlainText(rawTextHtml);

            var photoUrls = new List<string>();
            string? videoUrl = null;
            string? voiceUrl = null;
            bool isGif = false;

            // Never republish competitor-watermarked media from aggregator blogs ("no slop" policy!)
            if (!src.SkipMediaRepost)
            {
                foreach (Match pm in Regex.Matches(block, @"tgme_widget_message_photo_wrap[^>]+background-image:url\('([^']+)'\)"))
                {
                    var pUrl = WebUtility.HtmlDecode(pm.Groups[1].Value);
                    if (!string.IsNullOrWhiteSpace(pUrl) && !photoUrls.Contains(pUrl))
                        photoUrls.Add(pUrl);
                }

                var vidMatch = Regex.Match(block, @"<video[^>]*src=""([^""]+)""");
                if (vidMatch.Success)
                {
                    videoUrl = WebUtility.HtmlDecode(vidMatch.Groups[1].Value);
                    isGif = block.Contains("js-message_gif", StringComparison.OrdinalIgnoreCase) ||
                            block.Contains("message_video_player_gif", StringComparison.OrdinalIgnoreCase) ||
                            Regex.IsMatch(block, @"<video[^>]*\bloop\b", RegexOptions.IgnoreCase);
                }

                var voiceMatch = Regex.Match(block, @"<audio[^>]*src=""([^""]+)""");
                if (voiceMatch.Success)
                {
                    voiceUrl = WebUtility.HtmlDecode(voiceMatch.Groups[1].Value);
                }
            }

            int minLen = voiceUrl is not null ? 0 : ((videoUrl is not null || photoUrls.Count > 0) ? 18 : 60);
            if (rawText.Length < minLen)
                continue;

            if (LooksLikeAd(rawText, src.IsOfficial))
                continue;

            var cleanText = CleanEditorialText(rawText);
            if (cleanText.Length < minLen)
                continue;
            if (string.IsNullOrWhiteSpace(cleanText) && voiceUrl is not null)
                cleanText = "🎙 Овозли хабар / Аудио мурожаат";

            var lower = cleanText.ToLowerInvariant();
            bool mentionsChust = ChustKeywords.Any(k => lower.Contains(k));
            bool mentionsLocal = mentionsChust || LocalKeywords.Any(k => lower.Contains(k));
            bool isUrgent = UrgentKeywords.Any(k => lower.Contains(k));
            bool isRestoration = RestorationKeywords.Any(k => lower.Contains(k));
            bool isBudgetOrRepair = BudgetOrRepairKeywords.Any(k => lower.Contains(k));
            bool isDailyLife = EverydayLifeImpactKeywords.Any(k => lower.Contains(k));
            bool hasMedia = videoUrl is not null || voiceUrl is not null || photoUrls.Count > 0;

            if (src.RequireLocalKeyword && !mentionsLocal)
                continue;

            if (IsDryPoliticsOrProtocol(lower, mentionsChust))
                continue;

            if (src.Category == "news" && !mentionsLocal && !(isDailyLife && hasMedia))
                continue;

            if (!hasMedia && !isUrgent && !isRestoration && !mentionsChust)
                continue;

            bool isChust = mentionsChust || (src.Category == "chust" && !IsDryPoliticsOrProtocol(lower, false));
            bool isBigEvent = HighPriorityEventKeywords.Any(k => lower.Contains(k));
            bool isLightMemeOrVideo = !src.IsOfficial && videoUrl is not null && !isUrgent && !isBudgetOrRepair && cleanText.Length <= 220;

            int score = src.Priority;
            if (mentionsChust) score += 14;
            else if (isChust) score += 5;
            else if (mentionsLocal) score += 6;
            if (isBigEvent) score += 9;
            if (isUrgent) score += 6;
            if (isRestoration) score += 5;
            if (isBudgetOrRepair) score += 4;
            if (isDailyLife) score += 4;

            double ageHours = (DateTimeOffset.UtcNow - publishedAt).TotalHours;
            if (ageHours <= 6) score += 4;
            else if (ageHours <= 14) score += 2;

            if (videoUrl is not null) score += 13;
            else if (voiceUrl is not null) score += 11;
            else if (photoUrls.Count >= 2) score += 8;
            else if (photoUrls.Count == 1) score += 5;
            else score -= 8;

            posts.Add(new ScrapedPost
            {
                UniqueKey = $"tg:{dataPost}",
                SourceId = src.Id,
                SourceLabelUz = src.LabelUz,
                Category = src.Category,
                Icon = src.Icon,
                IsOfficial = src.IsOfficial,
                WatermarkMedia = src.WatermarkMedia,
                IsUrgent = isUrgent,
                IsChustSpecific = isChust,
                IsRestoration = isRestoration,
                IsBudgetOrRepair = isBudgetOrRepair,
                IsLightMemeOrVideo = isLightMemeOrVideo,
                IsDailyLifeImpact = isDailyLife,
                IsGif = isGif,
                Priority = score,
                RawText = rawText,
                CleanText = cleanText,
                PhotoUrls = photoUrls,
                VideoUrl = videoUrl,
                VoiceUrl = voiceUrl,
                OriginalUrl = $"https://t.me/{dataPost}",
                PublishedAtUtc = publishedAt,
                ContentHash = ComputeContentHash(cleanText),
                TopicTokens = ExtractTopicTokens(cleanText)
            });
        }

        return posts;
    }

    public async Task<List<ScrapedPost>> FetchRssAsync(SourceDef src, CancellationToken ct = default)
    {
        var xml = await _http.GetStringAsync(src.Url, ct);
        var doc = XDocument.Parse(xml);
        var posts = new List<ScrapedPost>();

        foreach (var item in doc.Descendants("item").Take(25))
        {
            var title = item.Element("title")?.Value?.Trim() ?? "";
            var desc = HtmlToPlainText(item.Element("description")?.Value ?? "");
            var link = item.Element("link")?.Value?.Trim() ?? "";
            var pubDateStr = item.Element("pubDate")?.Value?.Trim() ?? "";

            DateTimeOffset publishedAt = DateTimeOffset.UtcNow;
            if (DateTimeOffset.TryParse(pubDateStr, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var dt))
                publishedAt = dt;

            if ((DateTimeOffset.UtcNow - publishedAt).TotalHours > 36)
                continue;

            var combined = string.IsNullOrWhiteSpace(desc) ? title : $"{title}\n\n{desc}";
            var lower = combined.ToLowerInvariant();
            bool mentionsLocal = LocalKeywords.Any(k => lower.Contains(k));
            bool isChust = ChustKeywords.Any(k => lower.Contains(k));
            bool isUrgent = UrgentKeywords.Any(k => lower.Contains(k));
            bool isBudgetOrRepair = BudgetOrRepairKeywords.Any(k => lower.Contains(k));
            bool isDailyLife = EverydayLifeImpactKeywords.Any(k => lower.Contains(k));
            bool isBigEvent = HighPriorityEventKeywords.Any(k => lower.Contains(k));

            if (src.RequireLocalKeyword && !mentionsLocal)
                continue;

            if (!mentionsLocal && !isDailyLife && !isBigEvent)
                continue;

            var clean = CleanEditorialText(combined);
            if (clean.Length < 40) continue;

            var photos = new List<string>();
            var enc = item.Element("enclosure")?.Attribute("url")?.Value;
            if (!string.IsNullOrWhiteSpace(enc)) photos.Add(enc);

            if (IsDryPoliticsOrProtocol(lower, isChust))
                continue;
            if (photos.Count == 0 && !isUrgent && !isChust && !isBigEvent)
                continue;

            double ageHours = (DateTimeOffset.UtcNow - publishedAt).TotalHours;
            int rssScore = src.Priority
                + (isChust ? 14 : (mentionsLocal ? 6 : 0))
                + (isBigEvent ? 9 : 0)
                + (isBudgetOrRepair ? 4 : 0)
                + (isDailyLife ? 3 : 0)
                + (photos.Count > 0 ? 6 : -6)
                + (ageHours <= 6 ? 4 : (ageHours <= 14 ? 2 : 0));

            posts.Add(new ScrapedPost
            {
                UniqueKey = $"rss:{link}",
                SourceId = src.Id,
                SourceLabelUz = src.LabelUz,
                Category = src.Category,
                Icon = src.Icon,
                IsOfficial = src.IsOfficial,
                WatermarkMedia = src.WatermarkMedia,
                IsUrgent = isUrgent,
                IsChustSpecific = isChust,
                IsBudgetOrRepair = isBudgetOrRepair,
                IsDailyLifeImpact = isDailyLife,
                Priority = rssScore,
                RawText = combined,
                CleanText = clean,
                PhotoUrls = photos,
                OriginalUrl = link,
                PublishedAtUtc = publishedAt,
                ContentHash = ComputeContentHash(clean),
                TopicTokens = ExtractTopicTokens(clean)
            });
        }

        return posts;
    }

    public async Task<List<WeatherSummary>> FetchChustNamanganWeatherAsync(CancellationToken ct = default)
    {
        var cities = new[]
        {
            (Name: "Чуст тумани", Lat: "41.0033", Lon: "71.2378"),
            (Name: "Наманган шаҳри", Lat: "41.0011", Lon: "71.6683")
        };

        var list = new List<WeatherSummary>();
        foreach (var city in cities)
        {
            try
            {
                var url = $"https://api.open-meteo.com/v1/forecast?latitude={city.Lat}&longitude={city.Lon}&current_weather=true&daily=temperature_2m_max,temperature_2m_min&timezone=Asia%2FTashkent&forecast_days=1";
                var json = await _http.GetStringAsync(url, ct);
                using var doc = JsonDocument.Parse(json);
                var cw = doc.RootElement.GetProperty("current_weather");
                var daily = doc.RootElement.GetProperty("daily");
                list.Add(new WeatherSummary
                {
                    CityUz = city.Name,
                    CurrentTemp = cw.GetProperty("temperature").GetDouble(),
                    WindSpeed = cw.GetProperty("windspeed").GetDouble(),
                    WeatherCode = cw.GetProperty("weathercode").GetInt32(),
                    MinTemp = daily.GetProperty("temperature_2m_min")[0].GetDouble(),
                    MaxTemp = daily.GetProperty("temperature_2m_max")[0].GetDouble()
                });
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[WEATHER WARN] {city.Name}: {ex.Message}");
            }
        }
        return list;
    }

    public async Task<List<CurrencyRate>> FetchCbuRatesAsync(CancellationToken ct = default)
    {
        var list = new List<CurrencyRate>();
        try
        {
            var json = await _http.GetStringAsync("https://cbu.uz/uz/arkhiv-kursov-valyut/json/", ct);
            using var doc = JsonDocument.Parse(json);
            var wanted = new[] { "USD", "EUR", "RUB", "KZT" };
            var map = new Dictionary<string, CurrencyRate>();
            foreach (var el in doc.RootElement.EnumerateArray())
            {
                var code = el.GetProperty("Ccy").GetString() ?? "";
                if (!wanted.Contains(code)) continue;
                map[code] = new CurrencyRate
                {
                    Code = code,
                    Rate = el.GetProperty("Rate").GetString() ?? "",
                    Diff = el.GetProperty("Diff").GetString() ?? "",
                    Date = el.GetProperty("Date").GetString() ?? ""
                };
            }
            foreach (var code in wanted)
            {
                if (map.TryGetValue(code, out var rate))
                    list.Add(rate);
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[CBU WARN] {ex.Message}");
        }
        return list;
    }

    private static string? ExtractMessageTextDiv(string block)
    {
        var marker = Regex.Match(block, @"<div class=""tgme_widget_message_text js-message_text""[^>]*>");
        if (!marker.Success) return null;

        int start = marker.Index + marker.Length;
        int depth = 1;
        int pos = start;
        while (pos < block.Length && depth > 0)
        {
            int nextOpen = block.IndexOf("<div", pos, StringComparison.OrdinalIgnoreCase);
            int nextClose = block.IndexOf("</div>", pos, StringComparison.OrdinalIgnoreCase);
            if (nextClose == -1) break;
            if (nextOpen != -1 && nextOpen < nextClose)
            {
                depth++;
                pos = nextOpen + 4;
            }
            else
            {
                depth--;
                if (depth == 0)
                    return block[start..nextClose];
                pos = nextClose + 6;
            }
        }
        return null;
    }

    private static string HtmlToPlainText(string html)
    {
        var text = Regex.Replace(html, @"<br\s*/?>", "\n", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"</p>", "\n\n", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"<[^>]+>", "");
        text = WebUtility.HtmlDecode(text);
        text = text.Replace("\r\n", "\n").Replace("\r", "\n");
        text = Regex.Replace(text, @"\n{3,}", "\n\n");
        return text.Trim();
    }

    private static bool LooksLikeAd(string text, bool isOfficial)
    {
        var lower = text.ToLowerInvariant();
        if (AdIndicators.Any(ind => lower.Contains(ind)))
            return true;

        if (!isOfficial)
        {
            int phoneCount = Regex.Matches(text, @"\+?998[\s\-]?\d{2}[\s\-]?\d{3}").Count;
            if (phoneCount >= 2 && !lower.Contains("йўқол") && !lower.Contains("топил") && !lower.Contains("yo'qol") && !lower.Contains("topil"))
                return true;
        }
        return false;
    }

    private static string CleanEditorialText(string text)
    {
        var lines = text.Split('\n');
        var kept = new List<string>();
        foreach (var rawLine in lines)
        {
            var line = rawLine.Trim();
            var lower = line.ToLowerInvariant();

            if (StripLineIndicators.Any(ind => lower.Contains(ind)))
                continue;

            if (Regex.IsMatch(line, @"^(@[A-Za-z0-9_]+|https?://t\.me/\S+|t\.me/\S+|👉\s*@\S+|📲\s*@\S+)$"))
                continue;

            // Remove noisy standalone hashtag lines from source channels
            if (Regex.IsMatch(line, @"^(#[A-Za-zА-Яа-яЁёЎўҚқҒғҲҳ0-9_]+\s*)+$"))
                continue;

            line = Regex.Replace(line, @"https?://t\.me/\S+", "", RegexOptions.IgnoreCase);
            line = Regex.Replace(line, @"(?<![\w.])@[A-Za-z0-9_]{4,}", "");
            // Collapse 3+ repeated emoji sequences from Telegram custom-emoji placeholders (e.g. 😎😎😎😎😎😎 -> "")
            line = Regex.Replace(line, @"([\uD83C-\uDBFF][\uDC00-\uDFFF](?:\uFE0F|\u200D[\uD83C-\uDBFF][\uDC00-\uDFFF])?|[⚙️📌❗️⚡🔥✅📍])\1{2,}", "");
            line = Regex.Replace(line, @"(?:⚙️\s*){3,}", "");
            line = Regex.Replace(line, @"\s{2,}", " ").Trim();

            if (Regex.IsMatch(line, @"^[👉👇📲🔴🟢⚡✅🔥\-\|\s•·]+$"))
                continue;

            kept.Add(line);
        }

        var result = string.Join("\n", kept).Trim();
        result = Regex.Replace(result, @"\n{3,}", "\n\n");

        // Normalize Turkish-keyboard Uzbek Latin variants (ş/ç/ö/ğ)
        result = result
            .Replace("Ş", "SH").Replace("ş", "sh")
            .Replace("Ç", "Ch").Replace("ç", "ch")
            .Replace("Ö", "O‘").Replace("ö", "o‘")
            .Replace("Ğ", "G‘").Replace("ğ", "g‘");

        if (result.Length > 1350)
        {
            int cut = result.LastIndexOf('.', 1300);
            if (cut < 550) cut = 1300;
            result = result[..cut].Trim() + "...";
        }
        return result;
    }

    public static string ComputeContentHash(string text)
    {
        var normalized = Regex.Replace(ToCanonicalLatin(text), @"[^a-z0-9]", "");
        if (normalized.Length > 140)
            normalized = normalized[..140];
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(normalized));
        return Convert.ToHexString(bytes)[..16];
    }

    public static bool IsDryPoliticsOrProtocol(string lowerText, bool mentionsChust)
    {
        if (!PoliticalProtocolKeywords.Any(k => lowerText.Contains(k)))
            return false;

        bool directCitizenPolicy =
            lowerText.Contains("пенсия") || lowerText.Contains("pensiya") ||
            lowerText.Contains("нафақа") || lowerText.Contains("nafaqa") ||
            lowerText.Contains("ойлик") || lowerText.Contains("oylik") ||
            lowerText.Contains("маош") || lowerText.Contains("maosh") ||
            lowerText.Contains("дам олиш кун") || lowerText.Contains("dam olish kun") ||
            lowerText.Contains("таътил") || lowerText.Contains("ta'til") || lowerText.Contains("ta’til") ||
            lowerText.Contains("тариф") || lowerText.Contains("tarif") ||
            lowerText.Contains("субсидия") || lowerText.Contains("subsidiya");

        if (directCitizenPolicy)
            return false;

        if (mentionsChust && (EverydayLifeImpactKeywords.Any(k => lowerText.Contains(k)) || BudgetOrRepairKeywords.Any(k => lowerText.Contains(k))))
            return false;

        return true;
    }

    public static string ToCanonicalLatin(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        var sb = new StringBuilder(text.Length);
        foreach (var ch in text.ToLowerInvariant())
        {
            switch (ch)
            {
                case 'а': sb.Append('a'); break;
                case 'б': sb.Append('b'); break;
                case 'в': sb.Append('v'); break;
                case 'г': sb.Append('g'); break;
                case 'ғ': sb.Append("g"); break;
                case 'д': sb.Append('d'); break;
                case 'е': sb.Append('e'); break;
                case 'ё': sb.Append("yo"); break;
                case 'ж': sb.Append('j'); break;
                case 'з': sb.Append('z'); break;
                case 'и': sb.Append('i'); break;
                case 'й': sb.Append('y'); break;
                case 'к': sb.Append('k'); break;
                case 'қ': sb.Append('q'); break;
                case 'л': sb.Append('l'); break;
                case 'м': sb.Append('m'); break;
                case 'н': sb.Append('n'); break;
                case 'о': sb.Append('o'); break;
                case 'ў': sb.Append('o'); break;
                case 'п': sb.Append('p'); break;
                case 'р': sb.Append('r'); break;
                case 'с': sb.Append('s'); break;
                case 'т': sb.Append('t'); break;
                case 'у': sb.Append('u'); break;
                case 'ф': sb.Append('f'); break;
                case 'х': sb.Append('x'); break;
                case 'ҳ': sb.Append('h'); break;
                case 'ц': sb.Append("ts"); break;
                case 'ч': sb.Append("ch"); break;
                case 'ш': sb.Append("sh"); break;
                case 'щ': sb.Append("sh"); break;
                case 'ъ': case 'ь': case '\'': case '’': case '‘': case 'ʻ': case '`': break;
                case 'ы': sb.Append('i'); break;
                case 'э': sb.Append('e'); break;
                case 'ю': sb.Append("yu"); break;
                case 'я': sb.Append("ya"); break;
                default: sb.Append(ch); break;
            }
        }
        return sb.ToString();
    }

    public static List<string> ExtractTopicTokens(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return new();
        var lead = text.Length > 360 ? text[..360] : text;
        var canonical = ToCanonicalLatin(lead).Replace("davon", "dovon");
        var tokens = Regex.Matches(canonical, @"[a-z]{4,}|\d{3,}")
            .Select(m => m.Value)
            .Where(t => !TopicStopWords.Contains(t))
            .Select(t => char.IsDigit(t[0]) ? t : (t.Length > 5 ? t[..5] : t))
            .Distinct()
            .Take(12)
            .ToList();

        if (tokens.Count < 6 && text.Length > 360)
        {
            var fullCanonical = ToCanonicalLatin(text).Replace("davon", "dovon");
            foreach (var t in Regex.Matches(fullCanonical, @"[a-z]{4,}|\d{3,}")
                .Select(m => m.Value)
                .Where(t => !TopicStopWords.Contains(t))
                .Select(t => char.IsDigit(t[0]) ? t : (t.Length > 5 ? t[..5] : t)))
            {
                if (!tokens.Contains(t))
                {
                    tokens.Add(t);
                    if (tokens.Count >= 12) break;
                }
            }
        }
        return tokens;
    }

    public static bool IsSameTopic(IReadOnlyCollection<string> a, IReadOnlyCollection<string> b)
    {
        if (a.Count == 0 || b.Count == 0) return false;
        var setB = b as HashSet<string> ?? new HashSet<string>(b, StringComparer.Ordinal);
        int shared = 0;
        foreach (var t in a)
        {
            if (setB.Contains(t)) shared++;
        }
        int minLen = Math.Min(a.Count, b.Count);
        double overlap = (double)shared / minLen;
        return shared >= 3 || (minLen <= 6 && shared >= 2 && overlap >= 0.33);
    }
}
