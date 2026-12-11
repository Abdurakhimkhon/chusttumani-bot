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

            if ((DateTimeOffset.UtcNow - publishedAt).TotalDays > 7)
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
            if (src.RequireLocalKeyword && !LocalKeywords.Any(k => lower.Contains(k)))
                continue;

            bool isChust = src.Category == "chust" || ChustKeywords.Any(k => lower.Contains(k));
            bool isUrgent = UrgentKeywords.Any(k => lower.Contains(k));
            bool isRestoration = RestorationKeywords.Any(k => lower.Contains(k));
            bool isBudgetOrRepair = BudgetOrRepairKeywords.Any(k => lower.Contains(k));
            bool isLightMemeOrVideo = !src.IsOfficial && videoUrl is not null && !isUrgent && !isBudgetOrRepair && cleanText.Length <= 220;

            int score = src.Priority;
            if (isChust) score += 6;
            if (isUrgent) score += 4;
            if (isRestoration) score += 4;
            if (isBudgetOrRepair) score += 4;
            if (videoUrl is not null) score += 4;
            else if (photoUrls.Count >= 2) score += 4;
            else if (photoUrls.Count == 1) score += 3;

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
                IsGif = isGif,
                Priority = score,
                RawText = rawText,
                CleanText = cleanText,
                PhotoUrls = photoUrls,
                VideoUrl = videoUrl,
                VoiceUrl = voiceUrl,
                OriginalUrl = $"https://t.me/{dataPost}",
                PublishedAtUtc = publishedAt,
                ContentHash = ComputeContentHash(cleanText)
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

            if ((DateTimeOffset.UtcNow - publishedAt).TotalDays > 5)
                continue;

            var combined = string.IsNullOrWhiteSpace(desc) ? title : $"{title}\n\n{desc}";
            var lower = combined.ToLowerInvariant();
            if (src.RequireLocalKeyword && !LocalKeywords.Any(k => lower.Contains(k)))
                continue;

            var clean = CleanEditorialText(combined);
            if (clean.Length < 40) continue;

            var photos = new List<string>();
            var enc = item.Element("enclosure")?.Attribute("url")?.Value;
            if (!string.IsNullOrWhiteSpace(enc)) photos.Add(enc);

            bool isChust = ChustKeywords.Any(k => lower.Contains(k));
            bool isUrgent = UrgentKeywords.Any(k => lower.Contains(k));
            bool isBudgetOrRepair = BudgetOrRepairKeywords.Any(k => lower.Contains(k));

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
                Priority = src.Priority + (isChust ? 6 : 0) + (isBudgetOrRepair ? 4 : 0) + (photos.Count > 0 ? 3 : 0),
                RawText = combined,
                CleanText = clean,
                PhotoUrls = photos,
                OriginalUrl = link,
                PublishedAtUtc = publishedAt,
                ContentHash = ComputeContentHash(clean)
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
        var normalized = Regex.Replace(text.ToLowerInvariant(), @"[^a-zа-яёўқғҳ0-9]", "");
        if (normalized.Length > 140)
            normalized = normalized[..140];
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(normalized));
        return Convert.ToHexString(bytes)[..16];
    }
}
