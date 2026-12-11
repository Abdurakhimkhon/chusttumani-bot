using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace NamanganXalqiBot;

public static class Formatter
{
    public static string Esc(string text) => WebUtility.HtmlEncode(text);

    public static readonly CommunityPollDef[] ChustPolls =
    [
        new CommunityPollDef
        {
            Question = "⚡💧🔥 Чуст туманида бугун свет, газ ва ичимлик суви таъминоти қандай?",
            Options =
            [
                "✅ Барчаси яхши, узилиш йўқ",
                "⚡ Электрда узилиш бор",
                "🔥 Газ босими паст / йўқ",
                "💧 Ичимлик сувида муаммо бор",
                "❗ Бир нечтасида муаммо бор (ботга ёзаман)"
            ]
        },
        new CommunityPollDef
        {
            Question = "🛠 Чуст туманида ҳозир энг биринчи навбатда қайси муаммо ечилиши керак?",
            Options =
            [
                "🛣 Ички кўчалар ва йўллар таъмири",
                "⚡🔥 Электр ва газ таъминоти барқарорлиги",
                "💧 Тоза ичимлик суви",
                "🏥 Шифохона ва тез ёрдам сифати",
                "💡 Тунги кўча чироқлари ва ободонлаштириш"
            ],
            AllowsMultipleAnswers = true
        },
        new CommunityPollDef
        {
            Question = "🏛 Викторина: Чуст шаҳри қайси машҳур миллий ҳунармандчилиги билан бутун дунёга танилган?",
            Options =
            [
                "🔪 Чуст пичоғи ва дўпписи",
                "🏺 Риштон кулолчилиги",
                "🧶 Марғилон атласи",
                "🪵 Хива ёғоч ўймакорлиги"
            ],
            IsQuiz = true,
            CorrectOptionId = 0,
            ExplanationHtml = "✅ <b>Тўғри жавоб!</b> Чуст пичоғи ва Чуст дўпписи Ўзбекистоннинг энг машҳур миллий брендларидан биридир."
        },
        new CommunityPollDef
        {
            Question = "🌳 Чуст марказий боғи (Мавлоно Лутфуллоҳ боғи) ҳақида фикрингиз қандай?",
            Options =
            [
                "❤️ Жуда яхши кўраман, тез-тез бораман",
                "🌿 Яхши, лекин янада обод қилиш керак",
                "👨‍👩‍👧 Оилавий дам олиш учун қулай жойлар кўпайсин",
                "📸 Боғнинг суратларини каналга кўпроқ қўйинг"
            ]
        },
        new CommunityPollDef
        {
            Question = "⛽ Чустдаги метан заправкаларда бугун навбат ва иш режими қандай?",
            Options =
            [
                "🟢 Очиқ, навбат кам",
                "🟡 Очиқ, лекин навбат узун",
                "🔴 Кўпчилиги ёпиқ / лимит бор",
                "🚗 Мен бензин / электромобилда юраман"
            ]
        },
        new CommunityPollDef
        {
            Question = "💰 «Ташаббусли бюджет» (Open Budget) да маҳаллангизда нимага маблағ ажратилишини истайсиз?",
            Options =
            [
                "🛣 Кўчаларни асфальтлаш",
                "💧 Ичимлик суви қувурларини янгилаш",
                "🏫 Мактаб ва боғча таъмири",
                "⚡ Янги трансформатор ва симёғочлар",
                "⚽ Ёшлар учун спорт майдончаси"
            ],
            AllowsMultipleAnswers = true
        },
        new CommunityPollDef
        {
            Question = "📱 «Chust tumani» каналида қайси мавзуларни кўпроқ кўришни истайсиз?",
            Options =
            [
                "❗ Сув, свет, газ узилиши ва қачон ёниши",
                "🎥 Кўча ва маҳаллалардан жонли видео ва мурожаатлар",
                "🏗 Тумандаги таъмир, қурилиш ва бюджет хабарлари",
                "😄 Маҳаллий ҳазиллар, видео ва қизиқарли фактлар",
                "🔍 Йўқолди / Топилди ва иш ўринлари"
            ],
            AllowsMultipleAnswers = true
        },
        new CommunityPollDef
        {
            Question = "🥟 Чустда энг мазали сомса ва миллий таомлар қайси ҳудудда тайёрланади?",
            Options =
            [
                "📍 Чуст шаҳри маркази",
                "📍 Варзик томонларда",
                "📍 Олмос / Каркидон йўлида",
                "📍 Ғова / Бибиона томонларда",
                "🏠 Уйда тайёрланганига тенг келадигани йўқ!"
            ]
        },
        new CommunityPollDef
        {
            Question = "🛒 Бугун Чуст бозорида нарх-навони қандай баҳолайсиз?",
            Options =
            [
                "👍 Барқарор, аввалгидек",
                "📈 Баъзи маҳсулотлар бироз қимматлашган",
                "📉 Мева-сабзавот арзонлашган",
                "🤔 Бу ҳафта бозорга бормадим"
            ]
        },
        new CommunityPollDef
        {
            Question = "🛣 Чуст — Наманган ва Чуст — Тошкент (Қамчиқ) йўллари ҳолатини қандай баҳолайсиз?",
            Options =
            [
                "👍 Яхши ва хавфсиз",
                "😐 Ўртача, айрим жойларда таъмир керак",
                "👎 Тирбандлик ёки йўл нотекис",
                "🚗 Бу йўлдан кам юраман"
            ]
        },
        new CommunityPollDef
        {
            Question = "❄️ Маҳаллангиз қишки совуқ кунларга қай даражада тайёр?",
            Options =
            [
                "✅ Тўлиқ тайёр, иссиқлик яхши",
                "🔥 Суюлтирилган газ балонларини кутяпмиз",
                "⚡ Свет тез-тез ўчяпти",
                "🤝 Ҳаммаси яхшиланишига умид қиламиз"
            ]
        },
        new CommunityPollDef
        {
            Question = "🏛 Викторина: Чуст тумани Наманган вилоятининг қайси томонида жойлашган?",
            Options =
            [
                "🧭 Ғарбий қисмида (Поп ва Тўрақўрғон орасида)",
                "🧭 Шарқий чеккасида",
                "🧭 Жанубий чегарасида",
                "🧭 Вилоят марказининг ичида"
            ],
            IsQuiz = true,
            CorrectOptionId = 0,
            ExplanationHtml = "✅ <b>Тўғри!</b> Чуст тумани Наманган вилоятининг ғарбий қисмида, Поп, Косонсой, Тўрақўрғон ва Мингбулоқ туманлари билан чегарадош ҳудудда жойлашган."
        }
    ];

    public static readonly string[] WisdomReminders =
    [
        """
        🌿 <b>Кун келиб афсусланмаслик учун унутманг:</b>

        <blockquote>• Ота-онангиз ҳаёт экан — бугун қўнғироқ қилиб, ҳолидан хабар олинг.
        • Соғлиқ борида қадрига етинг, кичик муаммолар учун асабингизни еманг.
        • Вақт энг қиммат неъмат — уни гина ва беҳуда тортишувларга сарфламанг.
        • Қўлингиздан келган яхшиликни эртага қолдирманг.</blockquote>

        <i>Яқинларингизга ҳам эслатиб қўйинг.</i>
        """,
        """
        🤍 <b>Ҳаётдаги энг катта бойлик</b>

        Бойлик — банкдаги рақам ёки қиммат машина эмас.

        <blockquote>Эрталаб соғ-саломат уйғониш, оила дастурхони атрофида тинч ўтириш ва кечқурун виждонингиз хотиржам ҳолда уйқуга кетиш — мана ҳақиқий бахт.</blockquote>

        <i>Шукр қиладиган инсон доим бой бўлади.</i>
        """,
        """
        🧭 <b>Фарзанд тарбиясидаги олтин қоида</b>

        Фарзандингизга кўп насиҳат қилишингиз шарт эмас — у барибир сизнинг сўзларингизни эмас, балки <b>ўзингизнинг ҳаракатларингизни</b> такрорлайди.

        <blockquote>Уйда ота-онага ҳурмат, ростгўйлик ва меҳр бўлса — бола ҳам шундай улғаяди.</blockquote>
        """,
        """
        ☀️ <b>Қўшничилик ва маҳалла меҳри</b>

        Чустнинг энг чиройли фазилатларидан бири — қўшнига меҳр ва оғир кунда ёнма-ён туришдир.

        <blockquote>Бугун кўчада учраган кексаларга самимий салом беринг, кимгадир кичик ёрдам керак бўлса — четлаб ўтманг. Бир оғиз ширин сўз ҳам садақа.</blockquote>
        """,
        """
        ⏳ <b>Кеч бўлмасидан олдин...</b>

        Кўпчилик «кейинроқ улгураман» деб энг муҳим ишларни ортга суради:

        <blockquote>• Кечирим сўрашни;
        • Раҳмат айтишни;
        • Яқинлар билан дийдорлашишни;
        • Илм ва касб ўрганишни.</blockquote>

        <i>Бугунги кун энг яхши фурсатдир.</i>
        """
    ];

    public static string FormatWisdomPost(int index, BotConfig cfg)
    {
        var ch = cfg.ChannelUsername.TrimStart('@');
        var uzNow = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(5));

        if (uzNow.DayOfWeek == DayOfWeek.Friday)
        {
            return $"""
                🕌 <b>Жума айёмингиз муборак бўлсин, азиз чустликлар!</b>

                <blockquote>Аллоҳ таоло ушбу муборак кунда барча хонадонларга тинчлик-хотиржамлик, файзу барака, ота-оналаримизга узоқ умр ва беморларга шифо ато этсин.</blockquote>

                <i>Яқинларингизни Жума айёми билан табриклашни унутманг!</i>

                @{Esc(ch)}
                """;
        }

        var body = WisdomReminders[index % WisdomReminders.Length].Trim();
        return $"{body}\n\n@{Esc(ch)}";
    }

    public static object BuildWelcomeInlineKeyboard(BotConfig cfg)
    {
        var bot = cfg.BotUsername.TrimStart('@');
        return new
        {
            inline_keyboard = new[]
            {
                new[]
                {
                    new { text = "📩 Мурожаат / Хабар юбориш", url = $"https://t.me/{bot}?start=murojaat" },
                    new { text = "🔍 Йўқолди / Топилди", url = $"https://t.me/{bot}?start=topildi" }
                },
                new[]
                {
                    new { text = "👥 Дўстларни таклиф қилиш", url = $"https://t.me/{bot}?start=invite" },
                    new { text = "🌤 Об-ҳаво ва Валюта", url = $"https://t.me/{bot}?start=obhavo" }
                },
                new[]
                {
                    new { text = "📢 Реклама / Эълон бериш", url = $"https://t.me/{bot}?start=reklama" }
                }
            }
        };
    }

    public static string FormatGrowthInvitePost(BotConfig cfg)
    {
        var ch = cfg.ChannelUsername.TrimStart('@');
        var bot = cfg.BotUsername.TrimStart('@');
        return $"""
            🇺🇿 <b>Чустликлар, сафимиз кенгаймоқда!</b>

            <u><b>«{Esc(cfg.ChannelTitle)}»</b></u> — сув, свет, газ узилишлари, йўл таъмири, маҳалла хабарлари ва жонли видеоларни биринчи бўлиб етказадиган канал.

            <blockquote>📲 <b>Яқинларингиз ва маҳалла чатларингизга ҳам улашинг!</b>
            Қуйидаги тугма орқали шахсий таклиф ҳаволангизни олинг — энг фаол таклиф қилувчилар рейтингда кўринади ва совғалар ҳамда бепул рекламаларга эга бўлади.</blockquote>

            🤖 Шахсий ҳавола олиш: @{Esc(bot)}

            @{Esc(ch)}
            """;
    }

    public static object BuildGrowthInviteKeyboard(BotConfig cfg)
    {
        var bot = cfg.BotUsername.TrimStart('@');
        var ch = cfg.ChannelUsername.TrimStart('@');
        var shareText = Uri.EscapeDataString("Чуст туманининг энг тезкор хабарлари, сув/свет/газ эълонлари ва жонли видеолари шу ерда!");
        var shareUrl = Uri.EscapeDataString($"https://t.me/{ch}");
        return new
        {
            inline_keyboard = new[]
            {
                new[]
                {
                    new { text = "👥 Шахсий таклиф ҳаволамни олиш", url = $"https://t.me/{bot}?start=invite" }
                },
                new[]
                {
                    new { text = "📲 Дўстларга улашиш", url = $"https://t.me/share/url?url={shareUrl}&text={shareText}" }
                }
            }
        };
    }

    public static string FormatWelcomePinnedPost(BotConfig cfg)
    {
        var ch = cfg.ChannelUsername.TrimStart('@');
        var bot = cfg.BotUsername.TrimStart('@');

        return $"""
            🇺🇿 <b>Ассалому алайкум, ҳурматли чустликлар!</b>

            <u><b>«{Esc(cfg.ChannelTitle)}»</b></u> — Чуст шаҳри ва барча маҳаллалар (<i>Варзик, Олмос, Каркидон, Ғова, Ахча, Бибиона, Тинчлик, Мирзаобод, Янги Ўзбекистон, Баймақ</i>) ҳаётига оид энг тезкор ва жонли хабарлар канали.

            <blockquote>📌 <b>Бу ерда ҳар куни нималар бериб борилади?</b>

            💧 Сув, ⚡ электр ва 🔥 газ узилишлари ҳамда қачон қайта ёниши;
            🏗 Тумандаги йўл таъмири, қурилишлар ва ажратилаётган маблағлар;
            🎥 Чуст ва вилоятдан жонли видеолар, суратлар, маҳаллий ҳазиллар;
            🌤 Ҳар тонг Чуст об-ҳавоси, Қамчиқ довони ва валюта курслари;
            📊 Халқ фикрини ўрганувчи кунлик сўровномалар;
            🔍 Йўқолган/топилган ҳужжатлар ва карталар (мутлақо бепул).</blockquote>

            <blockquote expandable>☎️ <b>Чуст тумани учун реал ишонч ва тезкор рақамлар (босиб нусхаланг):</b>
            • 🏛 Чуст тумани ҳокимлиги ишонч телефони: <code>+998694233005</code>
            • 🏛 Ҳокимлик қабулхонаси: <code>+998694233600</code>
            • 🏗 Коммунал ва қурилиш бўлими (Чуст): <code>+998694233000</code>
            • 💧 Сув таъминоти (ягона бепул марказ): <code>1255</code> (@suvmuammobot)
            • ⚡ Электр тармоқлари (Чуст ТЭТК, Чустий 17): <code>1154</code>
            • 🔥 Газ авария («Чусттумангаз», Чустий 49): <code>104</code>
            • 🚨 ФВБ (МЧС): <code>1050</code>
            • 🚒 Ёнғин: <code>101</code>  |  🚓 ИИБ: <code>102</code>  |  🚑 Тез ёрдам: <code>103</code>

            💡 <i>Бу постни оила ва маҳалла чатингизга юбориб қўйинг — Чустнинг барча керакли рақамлари доим ёнингизда туради.</i></blockquote>

            📩 <b>Мурожаат ва хабар юбориш:</b> @{Esc(bot)}
            🛑 <b>Реклама бўлими:</b> @{Esc(bot)}

            @{Esc(ch)}
            """;
    }

    /// <summary>
    /// Formats scraped posts in a natural, human editorial style (NOT robotic templates!):
    /// - Airy paragraph-by-paragraph rhythm ("абзац после абзаца")
    /// - Contextual Telegram formatting (bold leads, quotes, expandable details, spoilers where natural)
    /// - Light, punchy captions for viral videos & memes (zero heavy headers or hashtag spam)
    /// </summary>
    public static string FormatScrapedPost(ScrapedPost post, BotConfig cfg, bool isMediaCaption)
    {
        var ch = cfg.ChannelUsername.TrimStart('@');
        var bot = cfg.BotUsername.TrimStart('@');

        // ARCHETYPE 1: Light viral video / local meme / everyday clip -> ultra-clean, zero robotic chrome!
        if (post.IsLightMemeOrVideo)
        {
            var airy = SplitIntoAiryParagraphs(post.CleanText, maxChars: 420);
            return $"""
                {Esc(airy)}

                @{Esc(ch)}
                """;
        }

        // Split clean text into readable headline + airy paragraphs
        var rawParagraphs = PrepareEditorialParagraphs(post.CleanText);
        string leadTitle = rawParagraphs[0];
        var bodyParas = rawParagraphs.Skip(1).ToList();

        // Pick a natural, human contextual emoji prefix for the headline (no robotic ALL-CAPS banners!)
        string leadEmoji = PickNaturalEmoji(post, leadTitle);
        string headlineHtml = HasLeadingEmoji(leadTitle)
            ? $"<b>{Esc(leadTitle)}</b>"
            : $"{leadEmoji} <b>{Esc(leadTitle)}</b>";

        // Add subtle contextual sub-tag ONLY for high-value utility / budget / road alerts
        string subBadge = "";
        if (post.IsRestoration)
            subBadge = "✅ <u>Таъминот тикланмоқда</u>\n\n";
        else if (post.Category == "water" && post.IsUrgent)
            subBadge = "❗ <u>Сув таъминоти бўйича огоҳлантириш</u>\n\n";
        else if (post.Category == "electricity" && post.IsUrgent)
            subBadge = "❗ <u>Электр таъминоти хабари</u>\n\n";
        else if (post.Category == "gas" && post.IsUrgent)
            subBadge = "❗ <u>Газ таъминоти хабари</u>\n\n";
        else if (post.Category == "fvb" && post.IsUrgent)
            subBadge = "❗ <u>ФВБ огоҳлантириши</u>\n\n";
        else if (post.Category == "yhxb")
            subBadge = "🚦 <u>Йўл ҳаракати хавфсизлиги</u>\n\n";
        else if (post.IsBudgetOrRepair)
            subBadge = "🏗 <u>Қурилиш, таъмир ва маблағлар</u>\n\n";

        int maxBodyChars = isMediaCaption ? 620 : 1450;
        var bodySb = new StringBuilder();

        if (bodyParas.Count > 0)
        {
            string joined = string.Join("\n\n", bodyParas);

            // Long story or multi-paragraph official report -> show 1st paragraph cleanly + collapsible expandable quote for the rest!
            if (bodyParas.Count >= 2 && joined.Length >= 240)
            {
                string firstPara = TrimCleanly(bodyParas[0], isMediaCaption ? 220 : 340);
                string restText = string.Join("\n\n", bodyParas.Skip(1));
                int remainBudget = Math.Max(140, maxBodyChars - firstPara.Length);
                restText = TrimCleanly(restText, remainBudget);

                bodySb.AppendLine(Esc(firstPara));
                bodySb.AppendLine();
                bodySb.AppendLine($"<blockquote expandable>{Esc(restText)}</blockquote>");
            }
            else if (post.IsUrgent || post.IsRestoration || post.IsBudgetOrRepair)
            {
                string trimmed = TrimCleanly(joined, maxBodyChars);
                bodySb.AppendLine($"<blockquote>{Esc(trimmed)}</blockquote>");
            }
            else
            {
                string trimmed = TrimCleanly(joined, maxBodyChars);
                bodySb.AppendLine(Esc(trimmed));
            }
        }

        // No repetitive "Манба: Чуст тумани ҳокимлиги" stamp on every post — keep clean primary-source editorial style!
        string footer = $"@{Esc(ch)}";

        var bodyStr = bodySb.ToString().Trim();
        var fullPost = string.IsNullOrEmpty(bodyStr)
            ? $"{subBadge}{headlineHtml}\n\n{footer}"
            : $"{subBadge}{headlineHtml}\n\n{bodyStr}\n\n{footer}";

        // Hard safety guard for Telegram 1024-char media caption limit
        if (isMediaCaption && fullPost.Length > 1000)
        {
            string compactBody = TrimCleanly(string.Join("\n\n", bodyParas), 460);
            fullPost = string.IsNullOrEmpty(compactBody)
                ? $"{headlineHtml}\n\n{footer}"
                : $"{headlineHtml}\n\n<blockquote expandable>{Esc(compactBody)}</blockquote>\n\n{footer}";
        }

        return fullPost;
    }

    public static string FormatMorningDigest(List<WeatherSummary> weatherList, List<CurrencyRate> rates, BotConfig cfg)
    {
        var ch = cfg.ChannelUsername.TrimStart('@');
        var bot = cfg.BotUsername.TrimStart('@');
        var uzNow = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(5));
        var dateStr = FormatUzbekDate(uzNow);

        var sb = new StringBuilder();
        sb.AppendLine("☀️ <b>Хайрли тонг, чустликлар!</b>");
        sb.AppendLine($"📅 <u>{Esc(dateStr)}</u>");
        sb.AppendLine();

        if (weatherList.Count > 0)
        {
            sb.AppendLine("🌤 <b>Бугунги об-ҳаво:</b>");
            sb.AppendLine("<blockquote>");
            foreach (var w in weatherList)
            {
                var cond = WeatherCodeToUz(w.WeatherCode);
                sb.AppendLine($"📍 <b>{Esc(w.CityUz)}:</b> {cond}");
                sb.AppendLine($"🌡 Ҳозир: <b>{FormatTemp(w.CurrentTemp)}</b> (кун давомида {FormatTemp(w.MinTemp)} ... {FormatTemp(w.MaxTemp)})  |  💨 {w.WindSpeed.ToString("0.0", CultureInfo.InvariantCulture)} км/с");
            }
            sb.AppendLine("</blockquote>");
            sb.AppendLine();
        }

        if (rates.Count > 0)
        {
            var rateDate = rates[0].Date;
            sb.AppendLine($"<blockquote expandable>💵 <b>Марказий банк валюта курслари ({Esc(rateDate)}):</b>");
            foreach (var r in rates)
            {
                string flag = r.Code switch
                {
                    "USD" => "🇺🇸 1 USD",
                    "EUR" => "🇪🇺 1 EUR",
                    "RUB" => "🇷🇺 1 RUB",
                    "KZT" => "🇰🇿 1 KZT",
                    _ => r.Code
                };
                string diffEmoji = r.Diff.StartsWith("-") ? "📉" : "📈";
                string diffSign = r.Diff.StartsWith("-") || r.Diff.StartsWith("+") ? r.Diff : "+" + r.Diff;
                sb.AppendLine($"• {flag} = <code>{Esc(r.Rate)}</code> сўм ({diffEmoji} {Esc(diffSign)})");
            }
            sb.AppendLine("</blockquote>");
            sb.AppendLine();
        }

        string dailyTip = weatherList.Count > 0 && weatherList[0].MinTemp <= 2
            ? "Эрталаб ва кечқурун совуқ! Иссиқ кийининг, сув қувурлари ва машина антифризини текшириб қўйинг 🧣"
            : "Кўчангизда сув, свет ёки йўл билан боғлиқ янгилик бўлса — дарҳол ботимизга ёзинг, биргаликда ёритамиз!";

        sb.AppendLine($"💡 <b>Кун эслатмаси:</b> <tg-spoiler>{Esc(dailyTip)}</tg-spoiler>");
        sb.AppendLine();
        sb.Append($"@{Esc(ch)}");

        return sb.ToString();
    }

    public static string FormatOwnerForwardCaption(string rawText, BotConfig cfg)
    {
        var ch = cfg.ChannelUsername.TrimStart('@');
        if (string.IsNullOrWhiteSpace(rawText))
            return $"@{Esc(ch)}";

        // Strip competitor handles and t.me links from forwarded caption cleanly
        var cleaned = Regex.Replace(rawText, @"https?://t\.me/\S+", "", RegexOptions.IgnoreCase);
        cleaned = Regex.Replace(cleaned, @"(?<![\w.])@[A-Za-z0-9_]{4,}", "");
        cleaned = Regex.Replace(cleaned, @"\n{3,}", "\n\n").Trim();

        if (string.IsNullOrWhiteSpace(cleaned))
            return $"@{Esc(ch)}";

        var airy = SplitIntoAiryParagraphs(cleaned, maxChars: 920);
        return $"{Esc(airy)}\n\n@{Esc(ch)}";
    }

    public static readonly (string FileName, string CaptionUz)[] PatrioticGifPresets =
    [
        ("chust_morning_uz.mp4", "🇺🇿 <b>Ассалому алайкум, жонажон Чуст!</b>\n\nКунингиз хайрли, баракали ва тинчлик-хотиржамликда ўтсин!"),
        ("chust_crest_uz.mp4", "🇺🇿 <b>Чуст тумани — қадимий тарих ва бунёдкорлик маскани.</b>\n\nЮртимиз тинч, осмонимиз мусаффо бўлсин!"),
        ("chust_evening_uz.mp4", "🌙 <b>Хайрли оқшом, азиз чустликлар!</b>\n\nБарча хонадонларга файзу барака ва осудалик тилаймиз.")
    ];

    public static string FormatPatrioticGifCaption(int index, BotConfig cfg)
    {
        var ch = cfg.ChannelUsername.TrimStart('@');
        var preset = PatrioticGifPresets[Math.Abs(index) % PatrioticGifPresets.Length];
        return $"{preset.CaptionUz}\n\n@{Esc(ch)}";
    }

    public static string FormatCitizenPost(string kind, string rawText, BotConfig cfg, string? signedCredit = null)
    {
        var ch = cfg.ChannelUsername.TrimStart('@');
        var bot = cfg.BotUsername.TrimStart('@');
        var airy = SplitIntoAiryParagraphs(rawText.Trim(), maxChars: 1200);
        string creditLine = !string.IsNullOrWhiteSpace(signedCredit)
            ? $"\n\n<i>👤 Юборди: {Esc(signedCredit)}</i>"
            : "";

        if (kind == "reklama")
        {
            return $"""
                📢 <b>Реклама / Эълон</b>

                {Esc(airy)}

                <i>📢 Реклама ва эълон бериш:</i> @{Esc(bot)}
                """;
        }

        if (kind == "lost_found")
        {
            return $"""
                ❗🔍 <b>Йўқолди / Топилди (Чуст)</b>

                <blockquote>{Esc(airy)}</blockquote>

                <i>Танишлар ва маҳалла гуруҳларига юбориб қўйинг — эгасига тезроқ етиб борсин!</i>{creditLine}

                @{Esc(ch)}
                """;
        }

        return $"""
            ❗📩 <b>Чуст аҳлидан мурожаат</b>

            <blockquote>{Esc(airy)}</blockquote>

            <i>Мутасадди ташкилотлардан мазкур ҳолатга эътибор қаратишларини сўраймиз.</i>{creditLine}

            @{Esc(ch)}
            """;
    }

    private static List<string> PrepareEditorialParagraphs(string cleanText)
    {
        var rawLines = cleanText.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(l => l.Trim())
            .Where(l => l.Length > 0)
            .ToList();

        var result = new List<string>();
        foreach (var line in rawLines)
        {
            // If a single block is long (> 260 chars), break it cleanly into 2-sentence paragraphs ("абзац после абзаца")
            if (line.Length > 260)
            {
                var sentences = Regex.Split(line, @"(?<=[\.\!\?])\s+")
                    .Where(s => !string.IsNullOrWhiteSpace(s))
                    .ToList();
                if (sentences.Count >= 3)
                {
                    var chunk = new StringBuilder();
                    int sentInChunk = 0;
                    foreach (var s in sentences)
                    {
                        if (chunk.Length > 0) chunk.Append(' ');
                        chunk.Append(s.Trim());
                        sentInChunk++;
                        if (sentInChunk >= 2 && chunk.Length >= 130)
                        {
                            result.Add(chunk.ToString());
                            chunk.Clear();
                            sentInChunk = 0;
                        }
                    }
                    if (chunk.Length > 0) result.Add(chunk.ToString());
                    continue;
                }
            }
            result.Add(line);
        }

        // If the entire post became 1 long paragraph with multiple sentences, pull sentence 1 as crisp headline
        if (result.Count == 1 && result[0].Length > 150)
        {
            var m = Regex.Match(result[0], @"^(.{30,150}?[\.\!\?])\s+(.+)$");
            if (m.Success)
            {
                return [m.Groups[1].Value.Trim(), m.Groups[2].Value.Trim()];
            }
        }

        return result.Count > 0 ? result : [cleanText];
    }

    private static string SplitIntoAiryParagraphs(string text, int maxChars)
    {
        var paras = PrepareEditorialParagraphs(text);
        var joined = string.Join("\n\n", paras);
        return TrimCleanly(joined, maxChars);
    }

    private static string PickNaturalEmoji(ScrapedPost post, string title)
    {
        if (post.IsRestoration) return "✅";
        if (post.Category == "water") return "💧";
        if (post.Category == "electricity") return "⚡";
        if (post.Category == "gas") return "🔥";
        if (post.Category == "fvb") return "🚨";
        if (post.Category == "yhxb") return "🚗";
        if (post.IsBudgetOrRepair) return "🏗";
        if (post.HasVideo) return "🎥";
        if (post.IsChustSpecific) return "📍";
        return "📰";
    }

    private static bool HasLeadingEmoji(string s)
    {
        if (string.IsNullOrEmpty(s)) return false;
        int cp = char.ConvertToUtf32(s, 0);
        return cp > 0x2000;
    }

    private static string TrimCleanly(string text, int maxLen)
    {
        if (text.Length <= maxLen) return text;
        int cut = text.LastIndexOf('\n', maxLen);
        if (cut < maxLen / 2) cut = text.LastIndexOf('.', maxLen);
        if (cut < maxLen / 2) cut = text.LastIndexOf(' ', maxLen);
        if (cut < maxLen / 2) cut = maxLen;
        return text[..cut].Trim().TrimEnd(',') + "...";
    }

    private static string FormatTemp(double t)
    {
        var rounded = Math.Round(t);
        return rounded > 0 ? $"+{rounded:0}°C" : $"{rounded:0}°C";
    }

    private static string WeatherCodeToUz(int code) => code switch
    {
        0 => "☀️ Очиқ осмон",
        1 or 2 => "⛅ Қисман булутли",
        3 => "☁️ Булутли",
        45 or 48 => "🌫 Туман",
        51 or 53 or 55 or 61 or 63 or 65 => "🌧 Ёмғир",
        71 or 73 or 75 or 77 or 85 or 86 => "❄️ Қор",
        80 or 81 or 82 => "🌦 Қисқа муддатли ёмғир",
        95 or 96 or 99 => "⛈ Момақалдироқ",
        _ => "🌤 Ўзгарувчан"
    };

    private static string FormatUzbekDate(DateTimeOffset dt)
    {
        string[] months =
        [
            "", "январ", "феврал", "март", "апрел", "май", "июн",
            "июл", "август", "сентябр", "октябр", "ноябр", "декабр"
        ];
        string weekday = dt.DayOfWeek switch
        {
            DayOfWeek.Monday => "Душанба",
            DayOfWeek.Tuesday => "Сешанба",
            DayOfWeek.Wednesday => "Чоршанба",
            DayOfWeek.Thursday => "Пайшанба",
            DayOfWeek.Friday => "Жума",
            DayOfWeek.Saturday => "Шанба",
            DayOfWeek.Sunday => "Якшанба",
            _ => ""
        };
        return $"{dt.Day} {months[dt.Month]} {dt.Year} йил, {weekday}";
    }
}
