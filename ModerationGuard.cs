using System.Text.Json;
using System.Text.RegularExpressions;

namespace NamanganXalqiBot;

public enum ModerationVerdict
{
    Allowed,
    RateLimited,
    ProfanityOrAbuse,
    ScamOrUnauthorizedSpam,
    AdOrPromo,
    LinkOrBotMention,
    ForwardedSpam,
    Banned
}

public sealed class ModerationResult
{
    public ModerationVerdict Verdict { get; init; }
    public string UserMessageUz { get; init; } = "";
    public string ReasonLog { get; init; } = "";
    public int StrikeCount { get; init; }
}

public static class ModerationGuard
{
    // Uzbek & Russian obscene / abusive roots (Cyrillic + Latin)
    private static readonly string[] ProfanityPatterns =
    [
        @"\b(сик|сикай|сикиш|сиквор|сикяп|қўтоқ|қотоқ|амлат|жалаб|ҳароми|хароми|онангни\s+с|оненгни\s+с|энангни|гандон|пидор|пидар|шлюх|мудак|дебил|долбоеб|долбоёб|ебан|ёбан|ебат|нахуй|похуй|хуйня|хуй|пизд|бляд|блять|сука|тварь|мразь)\w*",
        @"\b(sikay|sikish|sikvor|sikyap|siktir|qo'toq|qo‘toq|qotoq|jalab|haromi|onangni\s+s|enangni|gandon|pidor|pidar|blyad|blyat|nahuy|pohuy|pizd|ebat|yoban|suka|fuck|shit|bitch|whore)\w*"
    ];

    // Betting, casino, crypto scam, and adult spam
    private static readonly string[] ScamIndicators =
    [
        "1xbet", "mostbet", "melbet", "linebet", "winline", "betwinner", "pin-up", "pinup",
        "казино", "kazino", "қимор", "qimor", "ставка", "stavka", "криптосигнал", "тез пул ишлаш",
        "tez pul ishlash", "порно", "porno", "porn", "18+", "интим", "intim", "фоҳиша", "fohisha",
        "карта сотилади", "karta sotiladi", "обнал", "obnal", "пул кўпайтириш", "pul ko'paytirish"
    ];

    // Unsolicited commercial ads inside discussion group comments
    private static readonly string[] GroupAdIndicators =
    [
        "реклама", "reklama", "сотилади", "sotiladi", "чегирма", "chegirma", "акция", "aksiya",
        "ижарага", "ijaraga", "кредитга", "kreditga", "муддатли тўлов", "muddatli to'lov", "muddatli to‘lov",
        "умра сафар", "umra safar", "умра зиёрат", "umra ziyorat", "буюртма беринг", "buyurtma bering",
        "каналимизга", "kanalimizga", "каналимга", "kanalimga", "обуна бўлинг", "obuna bo'ling", "obuna bo‘ling",
        "аъзо бўлинг", "a'zo bo'ling", "арзон нархда", "arzon narxda", "иш бор", "ish bor",
        "доставка бор", "dostavka bor", "сотиб оламан", "sotib olaman", "курсга ёзилинг", "kursga yoziling"
    ];

    private static readonly Regex UrlRegex = new(
        @"(https?://\S+|t\.me/\S+|telegram\.me/\S+|wa\.me/\S+|www\.\S+|\b[a-z0-9\-]{2,}\.(uz|com|ru|net|org|me|io|xyz|tk|shop)\b)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex MentionRegex = new(
        @"@([A-Za-z0-9_]{4,})",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex PhoneRegex = new(
        @"(\+?998[\s\-\(\)]*\d{2}[\s\-\(\)]*\d{3}[\s\-]*\d{2}[\s\-]*\d{2}|\b(90|91|93|94|95|97|98|99|88|77|50|33)[\s\-\.]?\d{3}[\s\-\.]?\d{2}[\s\-\.]?\d{2}\b)",
        RegexOptions.Compiled);

    private static readonly Dictionary<long, List<DateTimeOffset>> _recentPrivateTimestamps = new();
    private static readonly Dictionary<long, List<(DateTimeOffset Time, string Norm)>> _recentGroupMsgs = new();

    private static readonly string[] AdInquiryAutoDetectKeywords =
    [
        "реклама", "reklama", "эълон", "elon", "e'lon", "e‘lon",
        "сотилади", "sotiladi", "ижара", "ijara", "иш бор", "ish bor", "вакансия", "vakansiya",
        "хизмат", "xizmat", "чегирма", "chegirma", "акция", "aksiya",
        "дўкон", "do'kon", "do‘kon", "доставка", "dostavka", "нархи", "narxi",
        "буюртма", "buyurtma", "ўқув марказ", "o'quv markaz", "o‘quv markaz", "клиника", "klinika",
        "прайс", "каналга қўй", "kanalga qo'y", "kanalga qoy", "неча пул", "necha pul", "қанча туради", "qancha turadi"
    ];

    public static bool LooksLikeAdOrAnnouncementRequest(string content)
    {
        if (string.IsNullOrWhiteSpace(content)) return false;
        var lower = content.ToLowerInvariant();
        if (lower.Contains("йўқол") || lower.Contains("топил") || lower.Contains("yo'qol") || lower.Contains("topil"))
            return false;
        return AdInquiryAutoDetectKeywords.Any(k => lower.Contains(k));
    }

    public static ModerationResult CheckSubmission(
        long userId,
        string mode,
        string content,
        BotState state)
    {
        if (state.BannedUserIds.Contains(userId))
        {
            return new ModerationResult
            {
                Verdict = ModerationVerdict.Banned,
                UserMessageUz = "🚫 <b>Кириш чекланган.</b> Қоидалар бузилгани сабабли ботдан фойдаланиш ҳуқуқингиз чекланган.",
                ReasonLog = "user_banned"
            };
        }

        var now = DateTimeOffset.UtcNow;
        if (!_recentPrivateTimestamps.TryGetValue(userId, out var list))
        {
            list = new List<DateTimeOffset>();
            _recentPrivateTimestamps[userId] = list;
        }
        list.RemoveAll(t => (now - t).TotalMinutes > 10);

        if (list.Count > 0 && (now - list[^1]).TotalSeconds < 5)
        {
            return new ModerationResult
            {
                Verdict = ModerationVerdict.RateLimited,
                UserMessageUz = "⏳ Илтимос, бироз кутинг (камида 5 сония) ва кейин қайта юборинг.",
                ReasonLog = "cooldown_5s"
            };
        }

        if (list.Count >= 3)
        {
            return new ModerationResult
            {
                Verdict = ModerationVerdict.RateLimited,
                UserMessageUz = "⏳ <b>Спамдан ҳимоя:</b> 10 дақиқа ичида кўпи билан 3 та хабар юбориш мумкин.",
                ReasonLog = "rate_limit_3_per_10m"
            };
        }

        var lower = content.ToLowerInvariant();
        if (ContainsProfanity(lower))
        {
            int strikes = AddPrivateStrike(userId, state);
            string msg = strikes >= 3
                ? "🚫 <b>Сиз блокландингиз!</b> Ноўрин сўзлар такрорлангани сабабли кириш чекланди."
                : $"⚠️ <b>Огоҳлантириш ({strikes}/3):</b> Ҳақоратли ва ноўрин сўзлар тақиқланади!";
            return new ModerationResult { Verdict = ModerationVerdict.ProfanityOrAbuse, UserMessageUz = msg, ReasonLog = $"profanity_{strikes}", StrikeCount = strikes };
        }

        if (ScamIndicators.Any(s => lower.Contains(s)))
        {
            int strikes = AddPrivateStrike(userId, state);
            string msg = strikes >= 3
                ? "🚫 <b>Сиз блокландингиз!</b> Тақиқланган спам/қимор хабарлари сабабли кириш ёпилди."
                : $"⛔ <b>Қабул қилинмади ({strikes}/3):</b> Қимор, фирибгарлик ва тақиқланган рекламалар жойланмайди.";
            return new ModerationResult { Verdict = ModerationVerdict.ScamOrUnauthorizedSpam, UserMessageUz = msg, ReasonLog = $"scam_{strikes}", StrikeCount = strikes };
        }

        if (mode != "reklama" && (UrlRegex.IsMatch(content) || MentionRegex.IsMatch(content)))
        {
            return new ModerationResult
            {
                Verdict = ModerationVerdict.LinkOrBotMention,
                UserMessageUz = "⚠️ <b>Ҳавола ёки @манзил аниқланди!</b>\nМурожаат бўлимида ташқи ҳаволалар мумкин эмас. Реклама учун <b>«📢 Реклама бериш»</b> тугмасини босинг.",
                ReasonLog = "unauthorized_link_in_appeal"
            };
        }

        list.Add(now);
        return new ModerationResult { Verdict = ModerationVerdict.Allowed };
    }

    /// <summary>
    /// Strict real-time moderator for the linked Discussion Group (`Chust tumani | Muhokama`):
    /// Blocks & deletes ALL ads, external links, bot links/mentions, forwarded ads, profanity, phone promos, and flood!
    /// </summary>
    public static ModerationResult CheckGroupComment(
        long userId,
        string content,
        JsonElement msg,
        BotConfig cfg,
        BotState state)
    {
        var ownChannel = cfg.ChannelUsername.TrimStart('@').ToLowerInvariant();
        var ownBot = cfg.BotUsername.TrimStart('@').ToLowerInvariant();

        // 1. Check forwarded messages from external channels / groups / bots (classic ad-spam trick!)
        if (msg.TryGetProperty("forward_origin", out _) || msg.TryGetProperty("forward_from_chat", out _) || msg.TryGetProperty("forward_from", out _))
        {
            int st = AddGroupStrike(userId, state);
            return new ModerationResult
            {
                Verdict = ModerationVerdict.ForwardedSpam,
                UserMessageUz = "Бошқа канал/гуруҳлардан переслать (реклама) қилиш тақиқланади",
                ReasonLog = $"grp_forward_{st}",
                StrikeCount = st
            };
        }

        // 2. Check Telegram message entities (catches hidden clickable hyperlinks, bot_command spam, external mentions!)
        if (HasForbiddenEntity(msg, "entities", ownChannel, ownBot) || HasForbiddenEntity(msg, "caption_entities", ownChannel, ownBot))
        {
            int st = AddGroupStrike(userId, state);
            return new ModerationResult
            {
                Verdict = ModerationVerdict.LinkOrBotMention,
                UserMessageUz = "Ҳавола (ссылка), бот манзили ёки бошқа канал рекламаси тақиқланади",
                ReasonLog = $"grp_entity_link_{st}",
                StrikeCount = st
            };
        }

        var lower = content.ToLowerInvariant();

        // 3. Profanity & swearing (including space-separated obfuscations)
        if (ContainsProfanity(lower))
        {
            int st = AddGroupStrike(userId, state);
            return new ModerationResult
            {
                Verdict = ModerationVerdict.ProfanityOrAbuse,
                UserMessageUz = "Сўкиниш ва ноўрин сўзлар қатъиян тақиқланади",
                ReasonLog = $"grp_profanity_{st}",
                StrikeCount = st
            };
        }

        // 4. External URLs or @mentions / bot usernames in raw text
        if (UrlRegex.IsMatch(content) || HasExternalMention(content, ownChannel, ownBot))
        {
            int st = AddGroupStrike(userId, state);
            return new ModerationResult
            {
                Verdict = ModerationVerdict.LinkOrBotMention,
                UserMessageUz = "Ҳавола (ссылка) ва бот/канал манзилларини ташлаш тақиқланади",
                ReasonLog = $"grp_url_mention_{st}",
                StrikeCount = st
            };
        }

        // 5. Scam / casino / betting / adult spam
        if (ScamIndicators.Any(s => lower.Contains(s)))
        {
            int st = AddGroupStrike(userId, state);
            return new ModerationResult
            {
                Verdict = ModerationVerdict.ScamOrUnauthorizedSpam,
                UserMessageUz = "Қимор ва шубҳали спам хабарлари тақиқланади",
                ReasonLog = $"grp_scam_{st}",
                StrikeCount = st
            };
        }

        // 6. Commercial ads & phone-number promos inside comments
        if (GroupAdIndicators.Any(a => lower.Contains(a)) || PhoneRegex.IsMatch(content))
        {
            int st = AddGroupStrike(userId, state);
            return new ModerationResult
            {
                Verdict = ModerationVerdict.AdOrPromo,
                UserMessageUz = $"Изоҳларда реклама ва телефон рақами қолдириш тақиқланади (реклама учун: @{cfg.BotUsername})",
                ReasonLog = $"grp_ad_{st}",
                StrikeCount = st
            };
        }

        // 7. Anti-flood & duplicate spam burst detection (max 4 comments / 25 sec)
        var now = DateTimeOffset.UtcNow;
        if (!_recentGroupMsgs.TryGetValue(userId, out var history))
        {
            history = new List<(DateTimeOffset, string)>();
            _recentGroupMsgs[userId] = history;
        }
        history.RemoveAll(x => (now - x.Time).TotalSeconds > 25);

        var norm = Regex.Replace(lower, @"\s+", "");
        bool isDup = norm.Length >= 8 && history.Any(x => x.Norm == norm);
        if (isDup || history.Count >= 4)
        {
            int st = AddGroupStrike(userId, state);
            return new ModerationResult
            {
                Verdict = ModerationVerdict.RateLimited,
                UserMessageUz = "Бир хил хабарни қайта-қайта юбориш (флуд/спам) тақиқланади",
                ReasonLog = $"grp_flood_{st}",
                StrikeCount = st
            };
        }

        history.Add((now, norm));
        return new ModerationResult { Verdict = ModerationVerdict.Allowed };
    }

    private static bool ContainsProfanity(string lower)
    {
        if (string.IsNullOrWhiteSpace(lower)) return false;
        // Also check collapsed version to catch "с.и.к" or "б л я"
        var collapsed = Regex.Replace(lower, @"(?<=[а-яёўқғҳa-z])[\.\-_\*]+(?=[а-яёўқғҳa-z])", "");
        foreach (var pattern in ProfanityPatterns)
        {
            if (Regex.IsMatch(lower, pattern, RegexOptions.IgnoreCase) ||
                Regex.IsMatch(collapsed, pattern, RegexOptions.IgnoreCase))
                return true;
        }
        return false;
    }

    private static bool HasExternalMention(string text, string ownChannel, string ownBot)
    {
        foreach (Match m in MentionRegex.Matches(text))
        {
            var handle = m.Groups[1].Value.ToLowerInvariant();
            if (handle == ownChannel || handle == ownBot) continue;
            return true;
        }
        return false;
    }

    private static bool HasForbiddenEntity(JsonElement msg, string propName, string ownChannel, string ownBot)
    {
        if (!msg.TryGetProperty(propName, out var entities) || entities.ValueKind != JsonValueKind.Array)
            return false;

        foreach (var ent in entities.EnumerateArray())
        {
            var type = ent.TryGetProperty("type", out var t) ? (t.GetString() ?? "") : "";
            if (type is "url" or "text_link")
            {
                if (ent.TryGetProperty("url", out var u))
                {
                    var urlStr = (u.GetString() ?? "").ToLowerInvariant();
                    if (urlStr.Contains($"t.me/{ownChannel}") || urlStr.Contains($"t.me/{ownBot}"))
                        continue;
                }
                return true;
            }
            if (type == "mention")
            {
                var fullText = msg.TryGetProperty(propName == "entities" ? "text" : "caption", out var txtEl) ? (txtEl.GetString() ?? "") : "";
                int off = ent.TryGetProperty("offset", out var o) ? o.GetInt32() : 0;
                int len = ent.TryGetProperty("length", out var l) ? l.GetInt32() : 0;
                if (off >= 0 && off + len <= fullText.Length)
                {
                    var handle = fullText.Substring(off, len).TrimStart('@').ToLowerInvariant();
                    if (handle == ownChannel || handle == ownBot)
                        continue;
                }
                return true;
            }
        }
        return false;
    }

    private static int AddPrivateStrike(long userId, BotState state)
    {
        state.UserStrikes.TryGetValue(userId, out int current);
        current++;
        state.UserStrikes[userId] = current;
        if (current >= 3)
            state.BannedUserIds.Add(userId);
        return current;
    }

    private static int AddGroupStrike(long userId, BotState state)
    {
        state.GroupStrikes.TryGetValue(userId, out int current);
        current++;
        state.GroupStrikes[userId] = current;
        return current;
    }
}
