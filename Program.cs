using System.Text;
using System.Text.Json;

namespace NamanganXalqiBot;

public static class Program
{
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };
    private static readonly string BaseDir = AppContext.BaseDirectory;
    private static string ProjectDir = "";
    private static string ConfigPath = "";
    private static string SourcesPath = "";
    private static string StatePath = "";

    private static BotConfig _cfg = new();
    private static List<SourceDef> _sources = new();
    private static BotState _state = new();
    private static WatermarkEngine _wm = null!;
    private static readonly SemaphoreSlim _stateLock = new(1, 1);

    private static object ChannelTarget => _cfg.ChannelChatId != 0
        ? (object)_cfg.ChannelChatId
        : "@" + _cfg.ChannelUsername.TrimStart('@');

    public static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        Console.InputEncoding = Encoding.UTF8;

        ProjectDir = ResolveProjectDir();
        ConfigPath = Path.Combine(ProjectDir, "config.json");
        SourcesPath = Path.Combine(ProjectDir, "sources.json");
        StatePath = Path.Combine(ProjectDir, "state.json");

        LoadConfigAndState();
        await TryPullCloudStateAsync();
        _wm = new WatermarkEngine(ProjectDir);

        var scraper = new SourceScraper();

        // Offline CLI utilities
        if (args.Length > 0 && args[0].Equals("--test-watermark", StringComparison.OrdinalIgnoreCase))
        {
            var handle = string.IsNullOrWhiteSpace(_cfg.ChannelUsername) ? "chusttumani_uz" : _cfg.ChannelUsername;
            var badgePath = _wm.EnsureBadgePng(handle);
            Console.WriteLine($"[BADGE OK] {badgePath} | FFmpeg={_wm.HasFfmpeg}");
            if (args.Length >= 3 && File.Exists(args[1]))
            {
                var raw = await File.ReadAllBytesAsync(args[1]);
                var stamped = _wm.WatermarkPhoto(raw, handle);
                await File.WriteAllBytesAsync(args[2], stamped);
                Console.WriteLine($"[PHOTO WM OK] {raw.Length / 1024}KB -> {stamped.Length / 1024}KB saved to {args[2]}");
            }
            return 0;
        }

        if (args.Length >= 3 && args[0].Equals("--test-watermark-video", StringComparison.OrdinalIgnoreCase) && File.Exists(args[1]))
        {
            var handle = string.IsNullOrWhiteSpace(_cfg.ChannelUsername) ? "chusttumani_uz" : _cfg.ChannelUsername;
            var raw = await File.ReadAllBytesAsync(args[1]);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var processed = await _wm.ProcessVideoWithWatermarkAsync(raw, handle, addWatermark: true);
            sw.Stop();
            await File.WriteAllBytesAsync(args[2], processed.Bytes);
            Console.WriteLine($"[VIDEO WM OK] {processed.Width}x{processed.Height} dur={processed.DurationSeconds}s elapsed={sw.Elapsed.TotalSeconds:F2}s -> {args[2]}");
            return 0;
        }

        if (args.Length > 0 && args[0].Equals("--test-scrape", StringComparison.OrdinalIgnoreCase))
        {
            var testPosts = await scraper.FetchAllSourcesAsync(_sources);
            Console.WriteLine($"Scraped {testPosts.Count} clean posts across {_sources.Count} sources.");
            foreach (var p in testPosts.OrderByDescending(x => x.Priority).ThenByDescending(x => x.PublishedAtUtc).Take(12))
            {
                var snippet = p.CleanText.Replace("\n", " ");
                if (snippet.Length > 95) snippet = snippet[..95] + "...";
                Console.WriteLine($"- [{p.SourceId}] prio={p.Priority} wm={p.WatermarkMedia} photos={p.PhotoUrls.Count} vid={p.HasVideo} gif={p.IsGif} | {snippet}");
            }
            return 0;
        }

        if (string.IsNullOrWhiteSpace(_cfg.BotToken))
        {
            Console.Error.WriteLine("[FATAL] bot_token is empty in config.json");
            return 1;
        }

        var userTg = new TelegramClient(_cfg.BotToken);
        var channelTg = await ResolveChannelClientAsync(userTg);

        await userTg.SetMyCommandsAsync();
        await SyncChannelMetaAsync(channelTg);
        await DetectOwnerAsync(userTg, channelTg);

        if (args.Length > 0)
        {
            switch (args[0].ToLowerInvariant())
            {
                case "--detect-owner":
                    Console.WriteLine($"OWNER_CHAT_ID={_cfg.OwnerChatId}");
                    return 0;

                case "--rebrand-channel":
                    string avatarPath = args.Length > 1 ? args[1] : "";
                    await RebrandChannelViaApiAsync(channelTg, avatarPath);
                    return 0;

                case "--set-group-avatar":
                    if (args.Length > 1 && File.Exists(args[1]) && _cfg.DiscussionChatId != 0)
                    {
                        bool ok = await channelTg.SetChatPhotoFromFileAsync(_cfg.DiscussionChatId, args[1]);
                        Console.WriteLine($"[SET GROUP AVATAR] ok={ok} chat={_cfg.DiscussionChatId}");
                    }
                    return 0;

                case "--set-avatar":
                    if (args.Length > 1 && File.Exists(args[1]))
                    {
                        bool ok = await channelTg.SetChatPhotoFromFileAsync(ChannelTarget, args[1]);
                        Console.WriteLine($"[SET AVATAR] ok={ok} file={args[1]}");
                    }
                    return 0;

                case "--cleanup-range":
                    if (args.Length >= 3 && long.TryParse(args[1], out var fromId) && long.TryParse(args[2], out var toId))
                    {
                        int deleted = 0;
                        for (long id = fromId; id <= toId; id++)
                        {
                            if (await channelTg.DeleteMessageAsync(ChannelTarget, id)) deleted++;
                        }
                        Console.WriteLine($"[CLEANUP] Deleted {deleted} old messages ({fromId}..{toId})");
                    }
                    return 0;

                case "--reset-seen":
                    _state.SeenKeys.Clear();
                    _state.SeenHashes.Clear();
                    _state.LastDigestDateUtc5 = "";
                    _state.LastPollDateUtc5 = "";
                    _state.NextPollIndex = 0;
                    await SaveStateAsync();
                    Console.WriteLine("[RESET] Cleared seen history.");
                    return 0;

                case "--edit-welcome":
                    if (args.Length > 1 && long.TryParse(args[1], out var wMsgId))
                    {
                        var text = Formatter.FormatWelcomePinnedPost(_cfg);
                        var kb = Formatter.BuildWelcomeInlineKeyboard(_cfg);
                        using var edDoc = await channelTg.CallAsync("editMessageText", new
                        {
                            chat_id = ChannelTarget,
                            message_id = wMsgId,
                            text,
                            parse_mode = "HTML",
                            disable_web_page_preview = true,
                            reply_markup = kb
                        });
                        Console.WriteLine($"[EDIT WELCOME] ok={edDoc?.RootElement.GetProperty("ok").GetBoolean()}");
                    }
                    return 0;

                case "--publish-welcome":
                    await PublishWelcomeAsync(channelTg);
                    return 0;

                case "--publish-digest":
                    await PublishDigestAsync(channelTg, scraper);
                    return 0;

                case "--publish-poll":
                    int pollCount = args.Length > 1 && int.TryParse(args[1], out var pc) ? pc : 1;
                    for (int i = 0; i < pollCount; i++)
                    {
                        await PublishNextCommunityPollAsync(channelTg);
                        if (i < pollCount - 1) await Task.Delay(1200);
                    }
                    return 0;

                case "--fetch-once":
                    int limit = args.Length > 1 && int.TryParse(args[1], out var n) ? n : 3;
                    bool mediaOnly = args.Length > 2 && args[2].Equals("--media-only", StringComparison.OrdinalIgnoreCase);
                    bool videoOnly = args.Length > 2 && args[2].Equals("--video-only", StringComparison.OrdinalIgnoreCase);
                    await RunScrapeCycleAsync(userTg, channelTg, scraper, forceAutoPost: true, maxToPublish: limit, ignoreQuietHours: true, requireMedia: mediaOnly, requireVideo: videoOnly);
                    return 0;

                case "--approve-all-bot-drafts":
                    await ApproveAllPendingBotDraftsAsync(userTg, channelTg);
                    return 0;

                case "--publish-gif":
                    int gifIdx = args.Length > 1 && int.TryParse(args[1], out var gi) ? gi : 0;
                    await PublishPatrioticGifAsync(channelTg, gifIdx);
                    return 0;
            }
        }

        Console.WriteLine($"[BOT STARTED v11 Cloud] Channel: @{_cfg.ChannelUsername} ({_cfg.ChannelTitle}) | Bot: @{_cfg.BotUsername} | FFmpeg={_wm.HasFfmpeg} ({_wm.FfmpegPath}) | AutoBot={_cfg.AutoPostOfficial} | DailyBotCap={_cfg.MaxBotPostsPerDay} | Owner: {_cfg.OwnerChatId}");

        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };
        AppDomain.CurrentDomain.ProcessExit += (_, _) => { try { cts.Cancel(); } catch { } };

        var startedAtUtc = DateTimeOffset.UtcNow;
        var healthTask = RunHealthServerAsync(startedAtUtc, cts.Token);
        var keepAliveTask = RunKeepAliveLoopAsync(cts.Token);
        var pollingTask = RunTelegramPollingLoopAsync(userTg, channelTg, scraper, cts.Token);
        var schedulerTask = RunSchedulerLoopAsync(userTg, channelTg, scraper, cts.Token);

        await Task.WhenAll(pollingTask, schedulerTask, healthTask, keepAliveTask);
        return 0;
    }

    private static async Task RunKeepAliveLoopAsync(CancellationToken ct)
    {
        var rawUrl = Environment.GetEnvironmentVariable("KEEPALIVE_URL")
                     ?? Environment.GetEnvironmentVariable("RENDER_EXTERNAL_URL")
                     ?? Environment.GetEnvironmentVariable("HF_SPACE_URL");
        if (string.IsNullOrWhiteSpace(rawUrl)) return;

        var targetUrl = rawUrl.Trim().TrimEnd('/') + (rawUrl.Contains("/health", StringComparison.OrdinalIgnoreCase) ? "" : "/health");
        Console.WriteLine($"[KEEPALIVE] Active every 10m -> {targetUrl}");

        while (!ct.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(TimeSpan.FromMinutes(10), ct);
                using var req = new HttpRequestMessage(HttpMethod.Get, targetUrl);
                using var resp = await _cloudSyncHttp.SendAsync(req, ct);
                Console.WriteLine($"[KEEPALIVE] {targetUrl} -> HTTP {(int)resp.StatusCode}");
            }
            catch (TaskCanceledException) { break; }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[KEEPALIVE WARN] {ex.Message}");
            }
        }
    }

    private static async Task RunHealthServerAsync(DateTimeOffset startedAtUtc, CancellationToken ct)
    {
        var portStr = Environment.GetEnvironmentVariable("PORT") ?? Environment.GetEnvironmentVariable("HEALTH_PORT") ?? "8080";
        if (!int.TryParse(portStr, out int port) || port <= 0) return;

        System.Net.Sockets.TcpListener? listener = null;
        try
        {
            listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Any, port);
            listener.Start();
            Console.WriteLine($"[HEALTH] Listening on http://0.0.0.0:{port}/health");

            while (!ct.IsCancellationRequested)
            {
                var client = await listener.AcceptTcpClientAsync(ct);
                _ = Task.Run(async () =>
                {
                    try
                    {
                        using (client)
                        using (var stream = client.GetStream())
                        {
                            var buf = new byte[512];
                            using var readCts = new CancellationTokenSource(1500);
                            try { _ = await stream.ReadAsync(buf.AsMemory(0, buf.Length), readCts.Token); } catch { }

                            var payload = JsonSerializer.Serialize(new
                            {
                                ok = true,
                                version = "v11-cloud",
                                channel = "@" + _cfg.ChannelUsername,
                                bot = "@" + _cfg.BotUsername,
                                auto_post_bot_news = _cfg.AutoPostOfficial,
                                subscribers_admin_only = true,
                                ffmpeg = _wm.HasFfmpeg,
                                uptime_sec = (long)(DateTimeOffset.UtcNow - startedAtUtc).TotalSeconds,
                                total_published = _state.TotalPublished,
                                today_published = _state.TodayPublishedCount,
                                bot_today_published = _state.TodayBotPublishedCount,
                                bot_daily_limit = _cfg.MaxBotPostsPerDay,
                                referrals = _state.ConfirmedReferrals.Count,
                                pending_ad_requests = _state.PendingDrafts.Values.Count(d => d.SenderUserId != 0 && d.Kind == "reklama"),
                                pending_user_appeals = _state.PendingDrafts.Values.Count(d => d.SenderUserId != 0 && d.Kind != "reklama"),
                                group_spam_deleted = _state.TotalGroupSpamDeleted
                            });
                            var bodyBytes = Encoding.UTF8.GetBytes(payload);
                            var header = $"HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: {bodyBytes.Length}\r\nConnection: close\r\n\r\n";
                            var headerBytes = Encoding.ASCII.GetBytes(header);
                            await stream.WriteAsync(headerBytes, ct);
                            await stream.WriteAsync(bodyBytes, ct);
                        }
                    }
                    catch { }
                }, ct);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Console.WriteLine($"[HEALTH INFO] Port {port} skipped ({ex.Message})");
        }
        finally
        {
            try { listener?.Stop(); } catch { }
        }
    }

    private static async Task<TelegramClient> ResolveChannelClientAsync(TelegramClient primary)
    {
        if (string.IsNullOrWhiteSpace(_cfg.ChannelPostToken) || _cfg.ChannelPostToken == _cfg.BotToken)
            return primary;

        try
        {
            using var meDoc = await primary.GetMeAsync();
            long primaryId = meDoc?.RootElement.GetProperty("result").GetProperty("id").GetInt64() ?? 0;
            if (primaryId != 0)
            {
                using var memDoc = await primary.CallAsync("getChatMember", new { chat_id = ChannelTarget, user_id = primaryId });
                var status = memDoc?.RootElement.GetProperty("result").GetProperty("status").GetString();
                if (status is "administrator" or "creator")
                    return primary;
            }
        }
        catch { }

        return new TelegramClient(_cfg.ChannelPostToken);
    }

    private static async Task SyncChannelMetaAsync(TelegramClient channelTg, CancellationToken ct = default)
    {
        try
        {
            using var doc = await channelTg.CallAsync("getChat", new { chat_id = ChannelTarget }, ct);
            if (doc is null || !doc.RootElement.TryGetProperty("ok", out var ok) || !ok.GetBoolean()) return;
            var res = doc.RootElement.GetProperty("result");
            bool changed = false;

            if (res.TryGetProperty("id", out var idEl) && idEl.GetInt64() != _cfg.ChannelChatId)
            {
                _cfg.ChannelChatId = idEl.GetInt64();
                changed = true;
            }
            if (res.TryGetProperty("username", out var uEl))
            {
                var uname = uEl.GetString() ?? "";
                if (!string.IsNullOrWhiteSpace(uname) && uname != _cfg.ChannelUsername)
                {
                    Console.WriteLine($"[CHANNEL SYNC] Username updated: @{_cfg.ChannelUsername} -> @{uname}");
                    _cfg.ChannelUsername = uname;
                    changed = true;
                }
            }
            if (res.TryGetProperty("title", out var tEl))
            {
                var title = tEl.GetString() ?? "";
                if (!string.IsNullOrWhiteSpace(title) && title != _cfg.ChannelTitle)
                {
                    _cfg.ChannelTitle = title;
                    changed = true;
                }
            }
            if (changed) await SaveConfigAsync();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[SYNC WARN] {ex.Message}");
        }
    }

    private static async Task RebrandChannelViaApiAsync(TelegramClient channelTg, string avatarPath)
    {
        var bot = _cfg.BotUsername.TrimStart('@');
        var title = "Chust tumani";
        var desc =
            "🇺🇿 Чуст тумани ва Наманган вилоятининг энг тезкор хабарлари, сув/свет/газ огоҳлантиришлари, маҳалла муаммолари ва эълонлари!\n\n" +
            $"🛑 РЕКЛАМА БЎЛИМИ @{bot}\n\n" +
            $"👉 Мурожаат юбориш @{bot}";

        bool okTitle = await channelTg.SetChatTitleAsync(ChannelTarget, title);
        bool okDesc = await channelTg.SetChatDescriptionAsync(ChannelTarget, desc);
        bool okPhoto = false;
        if (!string.IsNullOrWhiteSpace(avatarPath) && File.Exists(avatarPath))
            okPhoto = await channelTg.SetChatPhotoFromFileAsync(ChannelTarget, avatarPath);

        _cfg.ChannelTitle = title;
        await SaveConfigAsync();
        Console.WriteLine($"[REBRAND] title={okTitle} desc={okDesc} photo={okPhoto}");
    }

    private static string ResolveProjectDir()
    {
        var cwd = Directory.GetCurrentDirectory();
        if (File.Exists(Path.Combine(cwd, "config.json")) || File.Exists(Path.Combine(cwd, "sources.json")))
            return cwd;
        var dir = new DirectoryInfo(BaseDir);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "config.json")) || File.Exists(Path.Combine(dir.FullName, "sources.json")))
                return dir.FullName;
            dir = dir.Parent;
        }
        return cwd;
    }

    private static void LoadConfigAndState()
    {
        if (File.Exists(ConfigPath))
            _cfg = JsonSerializer.Deserialize<BotConfig>(File.ReadAllText(ConfigPath, Encoding.UTF8)) ?? new();
        var envTok = Environment.GetEnvironmentVariable("BOT_TOKEN");
        if (!string.IsNullOrWhiteSpace(envTok))
        {
            _cfg.BotToken = envTok.Trim();
            _cfg.ChannelPostToken = envTok.Trim();
        }
        var envOwner = Environment.GetEnvironmentVariable("OWNER_CHAT_ID");
        if (!string.IsNullOrWhiteSpace(envOwner) && long.TryParse(envOwner.Trim(), out var oid) && oid != 0)
            _cfg.OwnerChatId = oid;
        if (File.Exists(SourcesPath))
            _sources = JsonSerializer.Deserialize<List<SourceDef>>(File.ReadAllText(SourcesPath, Encoding.UTF8)) ?? new();
        if (File.Exists(StatePath))
        {
            try { _state = JsonSerializer.Deserialize<BotState>(File.ReadAllText(StatePath, Encoding.UTF8)) ?? new(); }
            catch (Exception ex) { Console.Error.WriteLine($"[STATE WARN] {ex.Message}"); _state = new(); }
        }
    }

    private static async Task SaveConfigAsync()
    {
        await _stateLock.WaitAsync();
        try
        {
            var tmp = ConfigPath + ".tmp";
            await File.WriteAllTextAsync(tmp, JsonSerializer.Serialize(_cfg, JsonOpts), Encoding.UTF8);
            File.Move(tmp, ConfigPath, overwrite: true);
        }
        finally { _stateLock.Release(); }
    }

    private static DateTimeOffset _lastKeepAliveUtc = DateTimeOffset.MinValue;

    private static async Task TryPingKeepAliveAsync(CancellationToken ct)
    {
        var spaceUrl = Environment.GetEnvironmentVariable("HF_SPACE_URL");
        if (string.IsNullOrWhiteSpace(spaceUrl)) return;
        if ((DateTimeOffset.UtcNow - _lastKeepAliveUtc).TotalHours < 4) return;
        _lastKeepAliveUtc = DateTimeOffset.UtcNow;

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, spaceUrl.Trim());
            var hfToken = Environment.GetEnvironmentVariable("HF_TOKEN");
            if (!string.IsNullOrWhiteSpace(hfToken))
                req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", hfToken.Trim());
            using var resp = await _cloudSyncHttp.SendAsync(req, ct);
            Console.WriteLine($"[KEEPALIVE] {spaceUrl} -> HTTP {(int)resp.StatusCode}");
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[KEEPALIVE WARN] {ex.Message}");
        }
    }

    private static DateTimeOffset _lastCloudSyncUtc = DateTimeOffset.MinValue;
    private static readonly HttpClient _cloudSyncHttp = new() { Timeout = TimeSpan.FromSeconds(35) };

    private static bool HasBotDailyBudget() => _state.TodayBotPublishedCount < Math.Max(1, _cfg.MaxBotPostsPerDay);

    private static bool IsAlreadyCoveredTopic(IReadOnlyCollection<string> tokens)
    {
        if (tokens.Count == 0) return false;
        var cutoff = DateTimeOffset.UtcNow.AddHours(-60);
        foreach (var fp in _state.RecentTopicFingerprints)
        {
            if (fp.DateUtc < cutoff) continue;
            if (SourceScraper.IsSameTopic(tokens, fp.Tokens))
                return true;
        }
        return false;
    }

    private static void RecordTopicFingerprint(string text, List<string>? precomputedTokens = null)
    {
        var tokens = (precomputedTokens is not null && precomputedTokens.Count > 0)
            ? precomputedTokens
            : SourceScraper.ExtractTopicTokens(text);
        if (tokens.Count == 0) return;
        _state.RecentTopicFingerprints.Add(new TopicFingerprint
        {
            DateUtc = DateTimeOffset.UtcNow,
            Tokens = tokens
        });
        if (_state.RecentTopicFingerprints.Count > 140)
            _state.RecentTopicFingerprints = _state.RecentTopicFingerprints.TakeLast(120).ToList();
    }

    private static async Task TryPullCloudStateAsync()
    {
        var hfToken = Environment.GetEnvironmentVariable("HF_TOKEN");
        var hfRepo = Environment.GetEnvironmentVariable("HF_STATE_REPO");
        if (string.IsNullOrWhiteSpace(hfToken) || string.IsNullOrWhiteSpace(hfRepo)) return;

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, $"https://huggingface.co/datasets/{hfRepo.Trim()}/resolve/main/state.json");
            req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", hfToken.Trim());
            using var resp = await _cloudSyncHttp.SendAsync(req);
            if (resp.IsSuccessStatusCode)
            {
                var json = await resp.Content.ReadAsStringAsync();
                var loaded = JsonSerializer.Deserialize<BotState>(json);
                if (loaded is not null)
                {
                    _state = loaded;
                    await File.WriteAllTextAsync(StatePath, json, Encoding.UTF8);
                    Console.WriteLine($"[CLOUD STATE RESTORED] {hfRepo} (published={_state.TotalPublished}, refs={_state.ConfirmedReferrals.Count})");
                }
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[CLOUD STATE PULL WARN] {ex.Message}");
        }
    }

    private static void ScheduleCloudStatePush(string json)
    {
        var hfToken = Environment.GetEnvironmentVariable("HF_TOKEN");
        var hfRepo = Environment.GetEnvironmentVariable("HF_STATE_REPO");
        if (string.IsNullOrWhiteSpace(hfToken) || string.IsNullOrWhiteSpace(hfRepo)) return;
        if ((DateTimeOffset.UtcNow - _lastCloudSyncUtc).TotalSeconds < 90) return;
        _lastCloudSyncUtc = DateTimeOffset.UtcNow;

        _ = Task.Run(async () =>
        {
            try
            {
                var b64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(json));
                var ndjson =
                    JsonSerializer.Serialize(new { key = "header", value = new { summary = "Auto-sync state.json" } }) + "\n" +
                    JsonSerializer.Serialize(new { key = "file", value = new { content = b64, path = "state.json", encoding = "base64" } }) + "\n";

                using var req = new HttpRequestMessage(HttpMethod.Post, $"https://huggingface.co/api/datasets/{hfRepo.Trim()}/commit/main");
                req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", hfToken.Trim());
                var ndContent = new ByteArrayContent(Encoding.UTF8.GetBytes(ndjson));
                ndContent.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/x-ndjson");
                req.Content = ndContent;
                using var resp = await _cloudSyncHttp.SendAsync(req);
                if (resp.IsSuccessStatusCode)
                    Console.WriteLine($"[CLOUD STATE SYNCED OK] {hfRepo.Trim()}");
                else
                    Console.Error.WriteLine($"[CLOUD STATE PUSH WARN] HTTP {(int)resp.StatusCode}");
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[CLOUD STATE PUSH WARN] {ex.Message}");
            }
        });
    }

    private static async Task SaveStateAsync()
    {
        await _stateLock.WaitAsync();
        try
        {
            if (_state.SeenKeys.Count > 3000)
                _state.SeenKeys = _state.SeenKeys.TakeLast(1500).ToHashSet();
            if (_state.SeenHashes.Count > 3000)
                _state.SeenHashes = _state.SeenHashes.TakeLast(1500).ToHashSet();

            var json = JsonSerializer.Serialize(_state, JsonOpts);
            var tmp = StatePath + ".tmp";
            await File.WriteAllTextAsync(tmp, json, Encoding.UTF8);
            File.Move(tmp, StatePath, overwrite: true);
            ScheduleCloudStatePush(json);

            // Automatic daily backup (keeps last 7 days safely on disk)
            var todayStr = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(5)).ToString("yyyy-MM-dd");
            var backupDir = Path.Combine(ProjectDir, "backups");
            var dailyBackup = Path.Combine(backupDir, $"state_{todayStr}.json");
            if (!File.Exists(dailyBackup))
            {
                Directory.CreateDirectory(backupDir);
                await File.WriteAllTextAsync(dailyBackup, json, Encoding.UTF8);
                foreach (var old in Directory.GetFiles(backupDir, "state_*.json").OrderByDescending(f => f).Skip(7))
                {
                    try { File.Delete(old); } catch { }
                }
            }
        }
        finally { _stateLock.Release(); }
    }

    private static async Task DetectOwnerAsync(TelegramClient userTg, TelegramClient channelTg)
    {
        if (_cfg.OwnerChatId != 0) return;

        using var adminsDoc = await channelTg.CallAsync("getChatAdministrators", new { chat_id = ChannelTarget });
        if (adminsDoc is not null && adminsDoc.RootElement.TryGetProperty("result", out var admins))
        {
            foreach (var adm in admins.EnumerateArray())
            {
                var status = adm.TryGetProperty("status", out var st) ? st.GetString() : "";
                if (status == "creator" && adm.TryGetProperty("user", out var usr))
                {
                    var uid = usr.GetProperty("id").GetInt64();
                    _cfg.OwnerChatId = uid;
                    await SaveConfigAsync();
                    Console.WriteLine($"[OWNER DETECTED VIA CHANNEL CREATOR] chat_id={uid}");
                    return;
                }
            }
        }
    }

    private static async Task PublishWelcomeAsync(TelegramClient channelTg)
    {
        var text = Formatter.FormatWelcomePinnedPost(_cfg);
        var kb = Formatter.BuildWelcomeInlineKeyboard(_cfg);
        var msgId = await channelTg.SendMessageAsync(ChannelTarget, text, replyMarkup: kb);
        if (msgId.HasValue)
        {
            await channelTg.PinChatMessageAsync(ChannelTarget, msgId.Value, disableNotification: true);
            _state.TotalPublished++;
            await SaveStateAsync();
            Console.WriteLine($"[WELCOME PUBLISHED & PINNED] msg_id={msgId.Value}");
        }
    }

    private static async Task PublishDigestAsync(TelegramClient channelTg, SourceScraper scraper)
    {
        var weather = await scraper.FetchChustNamanganWeatherAsync();
        var rates = await scraper.FetchCbuRatesAsync();
        if (weather.Count == 0 && rates.Count == 0) return;

        var html = Formatter.FormatMorningDigest(weather, rates, _cfg);
        var msgId = await channelTg.SendMessageAsync(ChannelTarget, html);
        if (msgId.HasValue)
        {
            var uzDate = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(5)).ToString("yyyy-MM-dd");
            _state.LastDigestDateUtc5 = uzDate;
            _state.TotalPublished++;
            await SaveStateAsync();
            Console.WriteLine($"[DIGEST PUBLISHED] msg_id={msgId.Value} date={uzDate}");
        }
    }

    private static async Task<long?> PublishNextCommunityPollAsync(TelegramClient channelTg, CancellationToken ct = default)
    {
        var polls = Formatter.ChustPolls;
        int idx = _state.NextPollIndex % polls.Length;
        var poll = polls[idx];

        var msgId = await channelTg.SendPollAsync(ChannelTarget, poll, ct);
        if (msgId.HasValue)
        {
            _state.NextPollIndex = (idx + 1) % polls.Length;
            _state.LastPollDateUtc5 = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(5)).ToString("yyyy-MM-dd");
            _state.TotalPollsSent++;
            _state.TotalPublished++;
            await SaveStateAsync();
            Console.WriteLine($"[POLL PUBLISHED] idx={idx} msg_id={msgId.Value}");
        }
        return msgId;
    }

    private static async Task<long?> PublishScrapedPostWithMediaAsync(TelegramClient channelTg, object targetChatId, ScrapedPost post, bool requireVideoStrict = false, CancellationToken ct = default)
    {
        var wmEngine = post.WatermarkMedia ? _wm : null;
        var wmHandle = post.WatermarkMedia ? _cfg.ChannelUsername : null;

        if (post.HasVoice)
        {
            var caption = Formatter.FormatScrapedPost(post, _cfg, isMediaCaption: true);
            var voiceId = await channelTg.SendVoiceAsync(targetChatId, post.VoiceUrl!, caption, ct: ct);
            if (voiceId.HasValue)
            {
                Console.WriteLine($"[VOICE POSTED] {post.SourceId} -> msg_id={voiceId.Value}");
                return voiceId;
            }
        }

        if (post.HasVideo)
        {
            var caption = Formatter.FormatScrapedPost(post, _cfg, isMediaCaption: true);
            long? vidId = post.IsGif
                ? await channelTg.SendAnimationAsync(targetChatId, post.VideoUrl!, caption, watermark: _wm, watermarkHandle: wmHandle, ct: ct)
                : await channelTg.SendVideoAsync(targetChatId, post.VideoUrl!, caption, watermark: _wm, watermarkHandle: wmHandle, ct: ct);

            if (vidId.HasValue)
            {
                Console.WriteLine($"[{(post.IsGif ? "GIF" : "VIDEO")} POSTED (wm={post.WatermarkMedia})] {post.SourceId} -> msg_id={vidId.Value}");
                return vidId;
            }
            // If video-only was requested, do NOT fall back to text
            if (requireVideoStrict) return null;
        }

        if (post.PhotoUrls.Count >= 2)
        {
            var caption = Formatter.FormatScrapedPost(post, _cfg, isMediaCaption: true);
            var albumId = await channelTg.SendMediaGroupFromUrlsAsync(targetChatId, post.PhotoUrls, caption, watermark: wmEngine, watermarkHandle: wmHandle, ct: ct);
            if (albumId.HasValue)
            {
                Console.WriteLine($"[ALBUM({Math.Min(5, post.PhotoUrls.Count)}) POSTED (wm={post.WatermarkMedia})] {post.SourceId} -> msg_id={albumId.Value}");
                return albumId;
            }
        }
        else if (post.PhotoUrls.Count == 1)
        {
            var caption = Formatter.FormatScrapedPost(post, _cfg, isMediaCaption: true);
            var photoId = await channelTg.SendPhotoAsync(targetChatId, post.PhotoUrls[0], caption, watermark: wmEngine, watermarkHandle: wmHandle, ct: ct);
            if (photoId.HasValue)
            {
                Console.WriteLine($"[PHOTO POSTED (wm={post.WatermarkMedia})] {post.SourceId} -> msg_id={photoId.Value}");
                return photoId;
            }
        }

        var fullHtml = Formatter.FormatScrapedPost(post, _cfg, isMediaCaption: false);
        var msgId = await channelTg.SendMessageAsync(targetChatId, fullHtml, ct: ct);
        if (msgId.HasValue)
            Console.WriteLine($"[TEXT POSTED] {post.SourceId} -> msg_id={msgId.Value}");
        return msgId;
    }

    private static async Task<string?> ResolveBotFileUrlAsync(TelegramClient botClient, string botToken, string fileId, CancellationToken ct)
    {
        using var doc = await botClient.CallAsync("getFile", new { file_id = fileId }, ct);
        if (doc is not null && doc.RootElement.TryGetProperty("ok", out var ok) && ok.GetBoolean())
        {
            var fp = doc.RootElement.GetProperty("result").GetProperty("file_path").GetString();
            if (!string.IsNullOrWhiteSpace(fp))
                return $"https://api.telegram.org/file/bot{botToken}/{fp}";
        }
        return null;
    }

    private static async Task RunSchedulerLoopAsync(TelegramClient userTg, TelegramClient channelTg, SourceScraper scraper, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await SyncChannelMetaAsync(channelTg, ct);

                var uzNow = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(5));
                var todayStr = uzNow.ToString("yyyy-MM-dd");

                if (_state.TodayDateUtc5 != todayStr)
                {
                    _state.TodayDateUtc5 = todayStr;
                    _state.TodayPublishedCount = 0;
                    _state.TodayBotPublishedCount = 0;
                    _state.TodayGroupSpamDeleted = 0;
                    await SaveStateAsync();
                }

                // 1) 07:30 Morning Weather + CBU Currency Digest
                if (_state.LastDigestDateUtc5 != todayStr &&
                    (uzNow.Hour > _cfg.DigestHourUtc5 || (uzNow.Hour == _cfg.DigestHourUtc5 && uzNow.Minute >= _cfg.DigestMinuteUtc5)) &&
                    uzNow.Hour < 12)
                {
                    if (_cfg.AutoPostOfficial && HasBotDailyBudget())
                    {
                        await PublishDigestAsync(channelTg, scraper);
                        _state.TodayPublishedCount++;
                        _state.TodayBotPublishedCount++;
                        await SaveStateAsync();
                    }
                    else if (!_cfg.AutoPostOfficial && _cfg.OwnerChatId != 0)
                    {
                        var weather = await scraper.FetchChustNamanganWeatherAsync(ct);
                        var rates = await scraper.FetchCbuRatesAsync(ct);
                        if (weather.Count > 0 || rates.Count > 0)
                        {
                            _state.LastDigestDateUtc5 = todayStr;
                            await SendDraftToOwnerAsync(userTg, new PendingDraft
                            {
                                Id = Guid.NewGuid().ToString("N")[..8],
                                Kind = "digest",
                                FormattedHtml = Formatter.FormatMorningDigest(weather, rates, _cfg),
                                SenderInfo = "Тонгги об-ҳаво ва валюта дайджести"
                            }, ct);
                            await SaveStateAsync();
                        }
                    }
                }

                // 2) 13:00 Daily Wisdom / Friday Juma Mubarak (paired with classy Chust GIF on Fridays!)
                if (_state.LastWisdomDateUtc5 != todayStr && uzNow.Hour >= 13 && uzNow.Hour < 16)
                {
                    var wHtml = Formatter.FormatWisdomPost(_state.NextWisdomIndex, _cfg);
                    _state.NextWisdomIndex = (_state.NextWisdomIndex + 1) % Formatter.WisdomReminders.Length;
                    _state.LastWisdomDateUtc5 = todayStr;
                    var fridayGif = uzNow.DayOfWeek == DayOfWeek.Friday
                        ? Path.Combine(ProjectDir, "assets", "gifs", "chust_crest_uz.mp4")
                        : null;

                    if (_cfg.AutoPostOfficial && HasBotDailyBudget())
                    {
                        long? wMsgId = (fridayGif is not null && File.Exists(fridayGif))
                            ? await channelTg.SendAnimationAsync(ChannelTarget, fridayGif, wHtml, ct: ct)
                            : await channelTg.SendMessageAsync(ChannelTarget, wHtml, ct: ct);
                        if (wMsgId.HasValue)
                        {
                            _state.TotalPublished++;
                            _state.TodayPublishedCount++;
                            _state.TodayBotPublishedCount++;
                            Console.WriteLine($"[WISDOM/JUMA AUTO-PUBLISHED] msg_id={wMsgId.Value}");
                        }
                        await SaveStateAsync();
                    }
                    else if (!_cfg.AutoPostOfficial && _cfg.OwnerChatId != 0)
                    {
                        await SendDraftToOwnerAsync(userTg, new PendingDraft
                        {
                            Id = Guid.NewGuid().ToString("N")[..8],
                            Kind = "wisdom",
                            FormattedHtml = wHtml,
                            LocalGifPath = (fridayGif is not null && File.Exists(fridayGif)) ? fridayGif : null,
                            IsGif = fridayGif is not null && File.Exists(fridayGif),
                            SenderInfo = uzNow.DayOfWeek == DayOfWeek.Friday ? "🕌 Жума муборак" : "🌿 Кунлик ибрат / эслатма"
                        }, ct);
                        await SaveStateAsync();
                    }
                }

                // 3) Sunday 11:00 Weekly Growth / Referral Community Post
                if (uzNow.DayOfWeek == DayOfWeek.Sunday && uzNow.Hour >= 11 && uzNow.Hour < 14 && _state.LastGrowthPostDateUtc5 != todayStr)
                {
                    _state.LastGrowthPostDateUtc5 = todayStr;
                    if (_cfg.AutoPostOfficial && HasBotDailyBudget())
                    {
                        var gId = await channelTg.SendMessageAsync(ChannelTarget, Formatter.FormatGrowthInvitePost(_cfg), Formatter.BuildGrowthInviteKeyboard(_cfg), ct: ct);
                        if (gId.HasValue)
                        {
                            _state.TotalPublished++;
                            _state.TodayPublishedCount++;
                            _state.TodayBotPublishedCount++;
                            Console.WriteLine($"[WEEKLY GROWTH AUTO-PUBLISHED] msg_id={gId.Value}");
                        }
                    }
                    else if (!_cfg.AutoPostOfficial && _cfg.OwnerChatId != 0)
                    {
                        await SendDraftToOwnerAsync(userTg, new PendingDraft
                        {
                            Id = Guid.NewGuid().ToString("N")[..8],
                            Kind = "growth",
                            FormattedHtml = Formatter.FormatGrowthInvitePost(_cfg),
                            SenderInfo = "📣 Ҳафталик ўсиш / таклиф пости"
                        }, ct);
                    }
                    await SaveStateAsync();
                }

                // 4) 18:30 Daily Chust Community Poll / Quiz
                if (_state.LastPollDateUtc5 != todayStr &&
                    (uzNow.Hour > _cfg.CommunityPollHourUtc5 || (uzNow.Hour == _cfg.CommunityPollHourUtc5 && uzNow.Minute >= _cfg.CommunityPollMinuteUtc5)) &&
                    uzNow.Hour < 22)
                {
                    if (_cfg.AutoPostOfficial && HasBotDailyBudget())
                    {
                        var pid = await PublishNextCommunityPollAsync(channelTg, ct);
                        if (pid.HasValue)
                        {
                            _state.TodayPublishedCount++;
                            _state.TodayBotPublishedCount++;
                            await SaveStateAsync();
                        }
                    }
                    else if (!_cfg.AutoPostOfficial && _cfg.OwnerChatId != 0)
                    {
                        _state.LastPollDateUtc5 = todayStr;
                        await SaveStateAsync();
                        var nextPoll = Formatter.ChustPolls[_state.NextPollIndex % Formatter.ChustPolls.Length];
                        await userTg.SendMessageAsync(_cfg.OwnerChatId,
                            $"📊 <b>Бугунги сўровнома тайёр (тасдиқлашингиз кутилмоқда):</b>\n\n<blockquote>{Formatter.Esc(nextPoll.Question)}</blockquote>",
                            replyMarkup: new
                            {
                                inline_keyboard = new[]
                                {
                                    new[] { new { text = "✅ Сўровномани каналга чиқариш", callback_data = "adm:poll" } }
                                }
                            },
                            ct: ct);
                    }
                }

                // 5) Continuous fast parallel scrape — strictly enforces daily bot limit (10/day); human & ad posts remain unlimited!
                int remainingBotBudget = Math.Max(0, _cfg.MaxBotPostsPerDay - _state.TodayBotPublishedCount);
                if (_cfg.AutoPostOfficial && remainingBotBudget <= 0)
                {
                    Console.WriteLine($"[BOT DAILY LIMIT] Reached {_state.TodayBotPublishedCount}/{_cfg.MaxBotPostsPerDay} bot posts today — skipping auto-scrape until tomorrow (human posts & ads remain unlimited).");
                }
                else
                {
                    int cycleLimit = _cfg.AutoPostOfficial
                        ? Math.Min(Math.Max(1, _cfg.MaxPostsPerCycle), remainingBotBudget)
                        : Math.Max(1, _cfg.MaxPostsPerCycle);
                    int scrapedCount = await RunScrapeCycleAsync(userTg, channelTg, scraper, forceAutoPost: false, maxToPublish: cycleLimit, ignoreQuietHours: false, requireMedia: false, ct: ct);
                    if (scrapedCount > 0 && _cfg.AutoPostOfficial)
                    {
                        _state.TodayPublishedCount += scrapedCount;
                        _state.TodayBotPublishedCount += scrapedCount;
                        await SaveStateAsync();
                    }
                }

                // 5b) External ingress keep-alive ping (for Hugging Face Spaces 48h sleep prevention)
                await TryPingKeepAliveAsync(ct);

                // 6) 22:00 Private Daily Executive Summary to Admin
                if (_state.LastDailySummaryDateUtc5 != todayStr && uzNow.Hour >= 22 && _cfg.OwnerChatId != 0)
                {
                    _state.LastDailySummaryDateUtc5 = todayStr;
                    await SaveStateAsync();
                    int pendingUsers = _state.PendingDrafts.Values.Count(d => d.SenderUserId != 0);
                    await userTg.SendMessageAsync(_cfg.OwnerChatId,
                        $"📊 <b>Кунлик ҳисобот ({todayStr}) — «{Formatter.Esc(_cfg.ChannelTitle)}»</b>\n\n" +
                        $"• 🤖 Бот бугун жойлади: <b>{_state.TodayBotPublishedCount} / {_cfg.MaxBotPostsPerDay} та</b> (жами бугун: {_state.TodayPublishedCount}, умумий: {_state.TotalPublished})\n" +
                        $"• 👤 Кўрилмаган обуначи хабарлари/эълонлари: <b>{pendingUsers} та</b>\n" +
                        $"• 👥 Реферал орқали келганлар: <b>{_state.ConfirmedReferrals.Count} та</b>\n" +
                        $"• 🛡 Бугун муҳокамада ўчирилган спам: <b>{_state.TodayGroupSpamDeleted} та</b> (жами: {_state.TotalGroupSpamDeleted})\n\n" +
                        $"<i>Бот 24/7 автоном режимда ишламоқда. Панел: /admin</i>",
                        ct: ct);
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[SCHEDULER ERR] {ex.Message}");
            }

            try
            {
                await Task.Delay(TimeSpan.FromMinutes(Math.Max(5, _cfg.PollIntervalMinutes)), ct);
            }
            catch (TaskCanceledException) { break; }
        }
    }

    private static async Task<int> RunScrapeCycleAsync(
        TelegramClient userTg,
        TelegramClient channelTg,
        SourceScraper scraper,
        bool forceAutoPost,
        int maxToPublish,
        bool ignoreQuietHours,
        bool requireMedia = false,
        bool requireVideo = false,
        CancellationToken ct = default)
    {
        var uzNow = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(5));
        bool isQuietHours = !ignoreQuietHours && (uzNow.Hour >= _cfg.QuietStartHourUtc5 || uzNow.Hour < _cfg.QuietEndHourUtc5);

        var scraped = await scraper.FetchAllSourcesAsync(_sources, ct);
        var fresh = new List<ScrapedPost>();
        int skippedSameTopic = 0;
        var ranked = scraped
            .Where(p => !_state.SeenKeys.Contains(p.UniqueKey) && !_state.SeenHashes.Contains(p.ContentHash))
            .Where(p => !requireMedia || p.HasVideo || p.HasVoice || p.HasPhotos)
            .Where(p => !requireVideo || p.HasVideo)
            .OrderByDescending(p => p.Priority)
            .ThenByDescending(p => p.HasVideo || p.HasVoice)
            .ThenByDescending(p => p.PhotoUrls.Count)
            .ThenByDescending(p => p.IsChustSpecific)
            .ThenByDescending(p => p.PublishedAtUtc)
            .ToList();

        foreach (var p in ranked)
        {
            if (IsAlreadyCoveredTopic(p.TopicTokens) || fresh.Any(existing => SourceScraper.IsSameTopic(existing.TopicTokens, p.TopicTokens)))
            {
                _state.SeenKeys.Add(p.UniqueKey);
                _state.SeenHashes.Add(p.ContentHash);
                skippedSameTopic++;
                continue;
            }
            fresh.Add(p);
        }

        if (fresh.Count == 0)
        {
            if (skippedSameTopic > 0) await SaveStateAsync();
            Console.WriteLine($"[SCRAPE] {uzNow:HH:mm} No new unique posts (deduped_same_topic={skippedSameTopic}).");
            return 0;
        }

        int acted = 0;
        var selected = new List<ScrapedPost>();
        var usedSources = new HashSet<string>();

        if (maxToPublish >= 2)
        {
            var firstVideo = fresh.FirstOrDefault(p => p.HasVideo && (!isQuietHours || p.IsUrgent));
            if (firstVideo is not null)
            {
                selected.Add(firstVideo);
                usedSources.Add(firstVideo.SourceId);
            }
            var firstPhoto = fresh.FirstOrDefault(p => p.HasPhotos && !selected.Contains(p) && (!isQuietHours || p.IsUrgent));
            if (firstPhoto is not null && selected.Count < maxToPublish)
            {
                selected.Add(firstPhoto);
                usedSources.Add(firstPhoto.SourceId);
            }
        }

        foreach (var p in fresh)
        {
            if (selected.Count >= maxToPublish) break;
            if (selected.Contains(p)) continue;
            if (isQuietHours && !p.IsUrgent) continue;
            if (usedSources.Contains(p.SourceId) && fresh.Select(x => x.SourceId).Distinct().Count() > selected.Count)
                continue;
            selected.Add(p);
            usedSources.Add(p.SourceId);
        }

        var candidates = requireVideo ? fresh.Take(8).ToList() : selected;
        foreach (var post in candidates)
        {
            if (acted >= maxToPublish) break;
            _state.SeenKeys.Add(post.UniqueKey);
            _state.SeenHashes.Add(post.ContentHash);

            bool shouldAutoPost = forceAutoPost ||
                                  (post.IsOfficial && _cfg.AutoPostOfficial) ||
                                  (!post.IsOfficial && _cfg.AutoPostRegionalNews);

            if (shouldAutoPost)
            {
                var msgId = await PublishScrapedPostWithMediaAsync(channelTg, ChannelTarget, post, requireVideoStrict: requireVideo, ct: ct);
                if (msgId.HasValue)
                {
                    _state.TotalPublished++;
                    RecordTopicFingerprint(post.CleanText, post.TopicTokens);
                    acted++;
                }
            }
            else if (_cfg.OwnerChatId != 0)
            {
                // Anti-flood guard: keep admin DM clean when >= 8 scraped drafts are waiting (urgent & Chust-specific always pass!)
                int waitingNews = _state.PendingDrafts.Values.Count(d => d.Kind == "news");
                if (!ignoreQuietHours && waitingNews >= 8 && !post.IsUrgent && !post.IsChustSpecific)
                    continue;

                var formatted = Formatter.FormatScrapedPost(post, _cfg, isMediaCaption: post.HasPhotos || post.HasVideo || post.HasVoice);
                await SendDraftToOwnerAsync(userTg, new PendingDraft
                {
                    Id = Guid.NewGuid().ToString("N")[..8],
                    Kind = "news",
                    FormattedHtml = formatted,
                    PhotoUrls = post.PhotoUrls,
                    VideoUrl = post.VideoUrl,
                    VoiceUrl = post.VoiceUrl,
                    IsGif = post.IsGif,
                    SenderInfo = $"{post.SourceLabelUz} ({post.OriginalUrl})"
                }, ct);
                RecordTopicFingerprint(post.CleanText, post.TopicTokens);
                acted++;
            }

            await Task.Delay(1500, ct);
        }

        await SaveStateAsync();
        return acted;
    }

    private static async Task RunTelegramPollingLoopAsync(TelegramClient userTg, TelegramClient channelTg, SourceScraper scraper, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var doc = await userTg.GetUpdatesAsync(_state.LastUpdateId + 1, timeoutSeconds: 20, ct);
                if (doc is not null && doc.RootElement.TryGetProperty("result", out var updates))
                {
                    foreach (var upd in updates.EnumerateArray())
                    {
                        var updId = upd.GetProperty("update_id").GetInt64();
                        _state.LastUpdateId = Math.Max(_state.LastUpdateId, updId);

                        if (upd.TryGetProperty("callback_query", out var cb))
                            await HandleCallbackQueryAsync(userTg, channelTg, scraper, cb, ct);
                        else if (upd.TryGetProperty("message", out var msg))
                            await HandleMessageAsync(userTg, channelTg, scraper, msg, ct);
                    }
                    await SaveStateAsync();
                }
            }
            catch (TaskCanceledException) { break; }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[POLL ERR] {ex.Message}");
                await Task.Delay(3000, ct);
            }
        }
    }

    private static async Task HandleMessageAsync(TelegramClient userTg, TelegramClient channelTg, SourceScraper scraper, JsonElement msg, CancellationToken ct)
    {
        var chatId = msg.GetProperty("chat").GetProperty("id").GetInt64();
        var msgId = msg.GetProperty("message_id").GetInt64();
        var chatType = msg.GetProperty("chat").GetProperty("type").GetString() ?? "";

        // REAL-TIME 24/7 DISCUSSION GROUP MODERATOR (deletes ads, profanity, bot links, URLs, spam, floods!)
        if (chatType is "group" or "supergroup")
        {
            await HandleGroupModerationAsync(userTg, msg, chatId, msgId, ct);
            return;
        }
        if (chatType != "private") return;

        if (_cfg.OwnerChatId == 0)
        {
            _cfg.OwnerChatId = chatId;
            await SaveConfigAsync();
        }

        bool isOwner = chatId == _cfg.OwnerChatId;
        var text = msg.TryGetProperty("text", out var tEl) ? (tEl.GetString() ?? "").Trim() : "";
        var caption = msg.TryGetProperty("caption", out var cEl) ? (cEl.GetString() ?? "").Trim() : "";
        var content = !string.IsNullOrEmpty(text) ? text : caption;

        var fromFirst = msg.TryGetProperty("from", out var fEl) && fEl.TryGetProperty("first_name", out var fn) ? fn.GetString() ?? "" : "";
        var fromUser = msg.TryGetProperty("from", out var fEl2) && fEl2.TryGetProperty("username", out var un) ? "@" + un.GetString() : $"ID:{chatId}";
        var senderLabel = $"{fromFirst} ({fromUser})";
        if (!string.IsNullOrWhiteSpace(fromFirst))
            _state.KnownUserNames[chatId] = fromFirst.Trim();

        if (text.StartsWith("/start "))
        {
            var param = text[7..].Trim().ToLowerInvariant();
            if (param.StartsWith("ref_") && long.TryParse(param[4..], out var inviterId) && inviterId != chatId)
            {
                if (!_state.ConfirmedReferrals.ContainsKey(chatId))
                {
                    _state.PendingReferrers[chatId] = inviterId;
                    await SaveStateAsync();
                    bool alreadySub = await channelTg.IsChannelMemberAsync(ChannelTarget, chatId, ct);
                    if (alreadySub)
                    {
                        await ConfirmReferralAsync(userTg, chatId, inviterId, ct);
                        await SendMainMenuAsync(userTg, chatId, isOwner, ct);
                        return;
                    }
                    await userTg.SendMessageAsync(chatId,
                        $"🇺🇿 <b>Хуш келибсиз!</b>\n\n" +
                        $"Сизни дўстингиз <b>«{Formatter.Esc(_cfg.ChannelTitle)}»</b> (@{Formatter.Esc(_cfg.ChannelUsername)}) каналига таклиф қилди.\n\n" +
                        "👇 Қуйидаги тугма орқали каналга обуна бўлинг ва <b>«✅ Обуна бўлдим»</b> тугмасини босинг:",
                        replyMarkup: new
                        {
                            inline_keyboard = new object[][]
                            {
                                new object[] { new { text = $"📢 «{_cfg.ChannelTitle}» каналига обуна бўлиш", url = $"https://t.me/{_cfg.ChannelUsername.TrimStart('@')}" } },
                                new object[] { new { text = "✅ Обуна бўлдим (текшириш)", callback_data = "ref:check" } }
                            }
                        },
                        ct: ct);
                    return;
                }
            }
            if (param == "murojaat") text = "/murojaat";
            else if (param == "topildi") text = "/topildi";
            else if (param is "reklama" or "ads" or "elon") text = "/reklama";
            else if (param == "obhavo") text = "/obhavo";
            else if (param == "invite") text = "/invite";
        }

        if (text == "/start" || text == "🏠 Бош меню")
        {
            _state.UserDialogs.Remove(chatId);
            await SendMainMenuAsync(userTg, chatId, isOwner, ct);
            return;
        }
        if (text == "/invite" || text == "👥 Дўстларни таклиф қилиш")
        {
            await SendReferralCardAsync(userTg, chatId, ct);
            return;
        }
        if (text == "/murojaat" || text == "📩 Мурожаат / Хабар юбориш")
        {
            _state.UserDialogs[chatId] = new UserDialogState { Mode = "murojaat" };
            await userTg.SendMessageAsync(chatId,
                "📩 <b>Мурожаат ёки тезкор хабар юбориш</b>\n\n" +
                "Чустдаги сув, свет, газ узилиши, кўча ёки маҳалла муаммоси ҳақида <b>матн, расм ёки видео</b> юборинг.\n" +
                "<blockquote>📍 Манзил (маҳалла, кўча номи)ни ёзишни унутманг — админ текшириб каналга жойлайди!</blockquote>",
                ct: ct);
            return;
        }
        if (text == "/topildi" || text == "🔍 Йўқолди / Топилди")
        {
            _state.UserDialogs[chatId] = new UserDialogState { Mode = "lost_found" };
            await userTg.SendMessageAsync(chatId,
                "🔍 <b>Йўқолди / Топилди эълони (БЕПУЛ)</b>\n\n" +
                "Йўқолган ёки топилган паспорт, ID-карта, пластик карта, телефон ёки буюм ҳақида <b>расм, қисқа тавсиф ва телефон рақамингизни</b> юборинг.",
                ct: ct);
            return;
        }
        if (text is "/reklama" or "/elon" or "📢 Реклама / Эълон бериш" or "📢 Реклама бериш")
        {
            _state.UserDialogs[chatId] = new UserDialogState { Mode = "reklama" };
            await userTg.SendMessageAsync(chatId,
                $"📢 <b>«{Formatter.Esc(_cfg.ChannelTitle)}» каналига реклама ёки эълон юбориш</b>\n\n" +
                "Матн, расм ёки видео ва боғланиш рақамингизни шу ерга юборинг — хабарингиз тўғридан-тўғри фақат админга махфий боради ва тез жавоб берилади.",
                ct: ct);
            return;
        }
        if (text == "/obhavo" || text == "🌤 Об-ҳаво ва Валюта")
        {
            var weather = await scraper.FetchChustNamanganWeatherAsync(ct);
            var rates = await scraper.FetchCbuRatesAsync(ct);
            var digest = Formatter.FormatMorningDigest(weather, rates, _cfg);
            await userTg.SendMessageAsync(chatId, digest, ct: ct);
            return;
        }

        if (isOwner && (text == "/admin" || text == "⚙️ Админ панел"))
        {
            await SyncChannelMetaAsync(channelTg, ct);
            await SendAdminPanelAsync(userTg, chatId, ct);
            return;
        }
        if (isOwner && text == "/fetch")
        {
            await userTg.SendMessageAsync(chatId, "🔄 Чуст ва Наманган манбаларидан тоза фото/видео хабарлар йиғилмоқда...", ct: ct);
            int count = await RunScrapeCycleAsync(userTg, channelTg, scraper, forceAutoPost: _cfg.AutoPostOfficial, maxToPublish: 2, ignoreQuietHours: true, ct: ct);
            await userTg.SendMessageAsync(chatId, $"✅ Янги ишлов берилган хабарлар сони: <b>{count}</b>", ct: ct);
            return;
        }
        if (isOwner && text == "/digest")
        {
            await PublishDigestAsync(channelTg, scraper);
            await userTg.SendMessageAsync(chatId, "✅ Бугунги об-ҳаво ва валюта курслари каналга жойланди!", ct: ct);
            return;
        }
        if (isOwner && text == "/poll")
        {
            var pid = await PublishNextCommunityPollAsync(channelTg, ct);
            await userTg.SendMessageAsync(chatId, pid.HasValue ? "✅ Янги Чуст сўровномаси каналга чиқарилди!" : "❌ Хатолик юз берди.", ct: ct);
            return;
        }
        if (isOwner && text == "/banned")
        {
            var bannedStr = _state.BannedUserIds.Count == 0
                ? "Ҳозирча блокланганлар йўқ."
                : string.Join("\n", _state.BannedUserIds.Select(id => $"• <code>{id}</code> (очиш: /unban {id})"));
            await userTg.SendMessageAsync(chatId, $"🚫 <b>Блокланган фойдаланувчилар ({_state.BannedUserIds.Count}):</b>\n\n{bannedStr}", ct: ct);
            return;
        }
        if (isOwner && text.StartsWith("/unban "))
        {
            if (long.TryParse(text[7..].Trim(), out var targetId) && _state.BannedUserIds.Remove(targetId))
            {
                _state.UserStrikes.Remove(targetId);
                await SaveStateAsync();
                await userTg.SendMessageAsync(chatId, $"✅ Фойдаланувчи <code>{targetId}</code> блокдан чиқарилди.", ct: ct);
            }
            else
            {
                await userTg.SendMessageAsync(chatId, "⚠️ Бундай ID блок рўйхатида топилмади.", ct: ct);
            }
            return;
        }

        if (text == "/cancel")
        {
            _state.UserDialogs.Remove(chatId);
            await SaveStateAsync();
            await userTg.SendMessageAsync(chatId, "✅ Амал бекор қилинди.", ct: ct);
            return;
        }

        // Extract media types (photo, video, GIF animation, audio, voice appeal, video note)
        string? photoFileId = null;
        if (msg.TryGetProperty("photo", out var photos) && photos.GetArrayLength() > 0)
            photoFileId = photos[photos.GetArrayLength() - 1].GetProperty("file_id").GetString();

        string? videoFileId = null;
        if (msg.TryGetProperty("video", out var vid) && vid.TryGetProperty("file_id", out var vfid))
            videoFileId = vfid.GetString();

        string? animFileId = null;
        if (msg.TryGetProperty("animation", out var anim) && anim.TryGetProperty("file_id", out var afid))
            animFileId = afid.GetString();

        string? audioFileId = null;
        if (msg.TryGetProperty("audio", out var aud) && aud.TryGetProperty("file_id", out var aufid))
            audioFileId = aufid.GetString();

        string? voiceFileId = null;
        if (msg.TryGetProperty("voice", out var voc) && voc.TryGetProperty("file_id", out var vocfid))
            voiceFileId = vocfid.GetString();

        string? videoNoteFileId = null;
        if (msg.TryGetProperty("video_note", out var vn) && vn.TryGetProperty("file_id", out var vnfid))
            videoNoteFileId = vnfid.GetString();

        bool hasAnyContent = !string.IsNullOrWhiteSpace(content) || photoFileId is not null || videoFileId is not null || animFileId is not null || audioFileId is not null || voiceFileId is not null || videoNoteFileId is not null;
        if (!hasAnyContent) return;

        // ADMIN INLINE DRAFT TEXT EDITOR (edit any bot/subscriber/owner draft before publishing!)
        if (isOwner && _state.UserDialogs.TryGetValue(chatId, out var editDlg) && editDlg.Mode == "admin_edit" && !string.IsNullOrEmpty(editDlg.EditDraftId))
        {
            var draftId = editDlg.EditDraftId;
            _state.UserDialogs.Remove(chatId);

            if (!_state.PendingDrafts.TryGetValue(draftId, out var editDraft))
            {
                await SaveStateAsync();
                await userTg.SendMessageAsync(chatId, "⚠️ Бу черновик аллақачон жойланган ёки ўчирилган.", ct: ct);
                return;
            }

            if (string.IsNullOrWhiteSpace(content))
            {
                await SaveStateAsync();
                await userTg.SendMessageAsync(chatId, "⚠️ Янги матн бўш бўлмаслиги керак. Қайтадан «✏️ Таҳрирлаш» тугмасини босинг.", ct: ct);
                return;
            }

            var chTag = "@" + _cfg.ChannelUsername.TrimStart('@');
            var editedBody = content.Trim();
            if (!editedBody.Contains(chTag, StringComparison.OrdinalIgnoreCase))
                editedBody = $"{editedBody}\n\n{chTag}";
            editDraft.FormattedHtml = Formatter.Esc(editedBody);
            await SaveStateAsync();

            await userTg.SendMessageAsync(chatId, "✅ <b>Матн янгиланди!</b> Қуйида тайёр кўриниши:", ct: ct);
            if (editDraft.IsOwnerForward)
                await SendOwnerForwardControlsAsync(userTg, chatId, editDraft, ct);
            else
                await SendDraftToOwnerAsync(userTg, editDraft, ct);
            return;
        }

        // ANONYMOUS 2-WAY ADMIN -> SUBSCRIBER REPLY BRIDGE (100% hides owner's personal Telegram account!)
        if (isOwner && _state.UserDialogs.TryGetValue(chatId, out var adminDlg) && adminDlg.Mode == "admin_reply" && adminDlg.ReplyTargetUserId != 0)
        {
            long targetUid = adminDlg.ReplyTargetUserId;
            string targetLabel = adminDlg.ReplyTargetLabel;
            bool isAdReply = adminDlg.ReplyIsAd;
            _state.UserDialogs.Remove(chatId);
            await SaveStateAsync();

            var replyBackKb = new
            {
                inline_keyboard = new[]
                {
                    new[]
                    {
                        isAdReply
                            ? new { text = "✍️ Реклама бўлимига жавоб ёзиш", callback_data = "user:reply_ad" }
                            : new { text = "✍️ Админга жавоб ёзиш", callback_data = "user:reply_admin" }
                    }
                }
            };
            string replyHeader = isAdReply
                ? $"📢 <b>«{Formatter.Esc(_cfg.ChannelTitle)}» реклама бўлимидан жавоб</b>"
                : $"📩 <b>«{Formatter.Esc(_cfg.ChannelTitle)}» админидан жавоб</b>";
            string adminReplyText = string.IsNullOrWhiteSpace(content)
                ? replyHeader
                : $"{replyHeader}:\n\n{Formatter.Esc(content)}";

            long? sentToUser = null;
            if (photoFileId is not null)
                sentToUser = await userTg.SendPhotoAsync(targetUid, photoFileId, adminReplyText, replyBackKb, ct: ct);
            else if (videoFileId is not null)
                sentToUser = await userTg.SendVideoAsync(targetUid, videoFileId, adminReplyText, replyBackKb, ct: ct);
            else if (animFileId is not null)
                sentToUser = await userTg.SendAnimationAsync(targetUid, animFileId, adminReplyText, replyBackKb, ct: ct);
            else if (voiceFileId is not null)
                sentToUser = await userTg.SendVoiceAsync(targetUid, voiceFileId, adminReplyText, replyBackKb, ct: ct);
            else if (audioFileId is not null)
                sentToUser = await userTg.SendAudioAsync(targetUid, audioFileId, adminReplyText, replyBackKb, ct: ct);
            else if (videoNoteFileId is not null)
            {
                sentToUser = await userTg.SendVideoNoteAsync(targetUid, videoNoteFileId, replyBackKb, ct: ct);
            }
            else
                sentToUser = await userTg.SendMessageAsync(targetUid, adminReplyText, replyBackKb, ct: ct);

            await userTg.SendMessageAsync(chatId,
                sentToUser.HasValue
                    ? $"✅ Жавобингиз <b>{Formatter.Esc(targetLabel)}</b> га бот орқали аноним юборилди (шахсий аккаунтингиз кўринмайди)."
                    : "⚠️ Обуначи ботга ёзишни блоклаган бўлиши мумкин — юбориб бўлмади.",
                ct: ct);
            return;
        }

        // OWNER FAST-PUBLISH & ZERO-DOWNLOAD FORWARD BRIDGE!
        if (isOwner && !_state.UserDialogs.ContainsKey(chatId))
        {
            var cleanCaption = Formatter.FormatOwnerForwardCaption(content, _cfg);
            var draft = new PendingDraft
            {
                Id = Guid.NewGuid().ToString("N")[..8],
                Kind = "owner",
                FormattedHtml = cleanCaption,
                PhotoFileId = photoFileId,
                VideoFileId = videoFileId,
                AnimationFileId = animFileId,
                AudioFileId = audioFileId,
                VoiceFileId = voiceFileId,
                VideoNoteFileId = videoNoteFileId,
                SourceChatId = chatId,
                SourceMessageId = msgId,
                IsOwnerForward = true,
                SenderInfo = "Админ пости"
            };
            _state.PendingDrafts[draft.Id] = draft;
            await SaveStateAsync();

            await SendOwnerForwardControlsAsync(userTg, chatId, draft, ct);
            return;
        }

        // CITIZEN SUBMISSION (auto-detects ad/announcement requests & routes privately to Owner!)
        string mode = _state.UserDialogs.TryGetValue(chatId, out var dlg) ? dlg.Mode : "murojaat";
        if (!isOwner && mode != "lost_found" && mode != "reklama" && ModerationGuard.LooksLikeAdOrAnnouncementRequest(content))
        {
            mode = "reklama";
        }
        if (!isOwner)
        {
            var check = ModerationGuard.CheckSubmission(chatId, mode, content, _state);
            if (check.Verdict != ModerationVerdict.Allowed)
            {
                _state.TotalBlockedSpam++;
                await SaveStateAsync();
                Console.WriteLine($"[MODERATION BLOCK] user={chatId} verdict={check.Verdict} reason={check.ReasonLog}");
                await userTg.SendMessageAsync(chatId, check.UserMessageUz, ct: ct);
                return;
            }
        }

        _state.UserDialogs.Remove(chatId);
        if (mode == "reklama") _state.TotalAdInquiries++;
        else _state.TotalCitizenSubmissions++;

        string mediaFallbackText = voiceFileId is not null ? "🎙 Овозли мурожаат юборилди"
            : audioFileId is not null ? "🎵 Аудио мурожаат юборилди"
            : videoNoteFileId is not null ? "🎥 Видео-хабар юборилди"
            : "(Медиа юборилди)";
        var formatted = Formatter.FormatCitizenPost(mode, string.IsNullOrWhiteSpace(content) ? mediaFallbackText : content, _cfg);
        var citizenDraft = new PendingDraft
        {
            Id = Guid.NewGuid().ToString("N")[..8],
            Kind = mode,
            FormattedHtml = formatted,
            PhotoFileId = photoFileId,
            VideoFileId = videoFileId,
            AnimationFileId = animFileId,
            AudioFileId = audioFileId,
            VoiceFileId = voiceFileId,
            VideoNoteFileId = videoNoteFileId,
            SourceChatId = chatId,
            SourceMessageId = msgId,
            SenderDisplayName = string.IsNullOrWhiteSpace(fromFirst) ? "Обуначимиз" : fromFirst.Trim(),
            SenderInfo = $"{(mode == "reklama" ? "РЕКЛАМА / ЭЪЛОН" : mode.ToUpperInvariant())} | {senderLabel}",
            SenderUserId = isOwner ? 0 : chatId
        };

        if (_cfg.OwnerChatId != 0)
            await SendDraftToOwnerAsync(userTg, citizenDraft, ct);

        string ack = mode == "reklama"
            ? "✅ <b>Реклама / эълон сўровингиз махфий тарзда админга юборилди!</b>\n🔒 Админ тез орада кўриб чиқиб, айнан шу бот орқали сизга жавоб беради."
            : "✅ <b>Раҳмат! Хабарингиз админга юборилди.</b>\nТекширилгандан сўнг каналга жойланади.";
        await userTg.SendMessageAsync(chatId, ack, ct: ct);
    }

    private static async Task HandleGroupModerationAsync(TelegramClient tg, JsonElement msg, long chatId, long msgId, CancellationToken ct)
    {
        // Only moderate our linked discussion group (or any group if DiscussionChatId not set)
        if (_cfg.DiscussionChatId != 0 && chatId != _cfg.DiscussionChatId)
            return;

        // NEVER delete automatic channel forwards (our own channel posts arriving in discussion!)
        if (msg.TryGetProperty("is_automatic_forward", out var autoFwd) && autoFwd.GetBoolean())
            return;

        // NEVER delete messages sent by our own channel or anonymous group admins
        if (msg.TryGetProperty("sender_chat", out var sc))
        {
            var scId = sc.TryGetProperty("id", out var sid) ? sid.GetInt64() : 0;
            if (scId == _cfg.ChannelChatId || scId == chatId)
                return;

            // Block comments posted anonymously as OTHER external channels (common Telegram ad-spam trick!)
            await tg.DeleteMessageAsync(chatId, msgId, ct);
            _state.TotalGroupSpamDeleted++;
            await SaveStateAsync();
            Console.WriteLine($"[GROUP MOD] Deleted external channel-comment spam sender_chat={scId} msg={msgId}");
            return;
        }

        if (!msg.TryGetProperty("from", out var fromEl))
            return;

        var userId = fromEl.GetProperty("id").GetInt64();
        bool isBotSender = fromEl.TryGetProperty("is_bot", out var ib) && ib.GetBoolean();
        if (userId == _cfg.OwnerChatId || isBotSender)
            return;

        // Never delete messages from group admins
        try
        {
            using var memDoc = await tg.CallAsync("getChatMember", new { chat_id = chatId, user_id = userId }, ct);
            var status = memDoc?.RootElement.GetProperty("result").GetProperty("status").GetString();
            if (status is "creator" or "administrator")
                return;
        }
        catch { }

        var text = msg.TryGetProperty("text", out var tEl) ? (tEl.GetString() ?? "").Trim() : "";
        var caption = msg.TryGetProperty("caption", out var cEl) ? (cEl.GetString() ?? "").Trim() : "";
        var content = !string.IsNullOrEmpty(text) ? text : caption;
        var firstName = fromEl.TryGetProperty("first_name", out var fn) ? (fn.GetString() ?? "Фойдаланувчи") : "Фойдаланувчи";

        var verdict = ModerationGuard.CheckGroupComment(userId, content, msg, _cfg, _state);
        if (verdict.Verdict == ModerationVerdict.Allowed)
            return;

        // Instant delete + graduated enforcement (Strike 1: warn, Strike 2: 1h mute, Strike 3: permanent ban)
        await tg.DeleteMessageAsync(chatId, msgId, ct);
        _state.TotalGroupSpamDeleted++;
        _state.TodayGroupSpamDeleted++;
        await SaveStateAsync();

        Console.WriteLine($"[GROUP MOD BLOCK] user={userId} ({firstName}) verdict={verdict.Verdict} strike={verdict.StrikeCount} reason={verdict.ReasonLog}");

        string penaltyNotice;
        if (verdict.StrikeCount >= 3)
        {
            await tg.BanChatMemberAsync(chatId, userId, ct);
            penaltyNotice = $"🚫 <b>{Formatter.Esc(firstName)}</b> гуруҳдан блокланди (3/3 қоида бузилиши: {Formatter.Esc(verdict.UserMessageUz)}).";
        }
        else if (verdict.StrikeCount == 2)
        {
            await tg.RestrictChatMemberAsync(chatId, userId, muteSeconds: 3600, ct);
            penaltyNotice = $"🔇 <b>{Formatter.Esc(firstName)}</b>, {Formatter.Esc(verdict.UserMessageUz)}!\n1 соатга ёзиш чекланди (2/3).";
        }
        else
        {
            penaltyNotice = $"⚠️ <b>{Formatter.Esc(firstName)}</b>, {Formatter.Esc(verdict.UserMessageUz)}! (Огоҳлантириш 1/3)";
        }

        // Send brief warning and auto-delete our own warning after 12 seconds to keep comments spotless!
        var warnMsgId = await tg.SendMessageAsync(chatId, penaltyNotice, ct: ct);
        if (warnMsgId.HasValue)
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(12000);
                    await tg.DeleteMessageAsync(chatId, warnMsgId.Value);
                }
                catch { }
            });
        }
    }

    private static async Task HandleCallbackQueryAsync(TelegramClient userTg, TelegramClient channelTg, SourceScraper scraper, JsonElement cb, CancellationToken ct)
    {
        var cbId = cb.GetProperty("id").GetString() ?? "";
        var data = cb.TryGetProperty("data", out var dEl) ? dEl.GetString() ?? "" : "";
        var fromId = cb.GetProperty("from").GetProperty("id").GetInt64();
        var msgChatId = cb.GetProperty("message").GetProperty("chat").GetProperty("id").GetInt64();
        var msgId = cb.GetProperty("message").GetProperty("message_id").GetInt64();

        // Public subscriber callbacks (referral verification & leaderboard)
        if (data == "ref:check")
        {
            bool subscribed = await channelTg.IsChannelMemberAsync(ChannelTarget, fromId, ct);
            if (!subscribed)
            {
                await userTg.AnswerCallbackQueryAsync(cbId, "❗ Аввал каналга обуна бўлинг, кейин яна босинг!", ct);
                return;
            }

            if (_state.PendingReferrers.TryGetValue(fromId, out var inviterId) && !_state.ConfirmedReferrals.ContainsKey(fromId) && inviterId != fromId)
            {
                await ConfirmReferralAsync(userTg, fromId, inviterId, ct);
                await userTg.AnswerCallbackQueryAsync(cbId, "✅ Обуна тасдиқланди! Хуш келибсиз!", ct);
            }
            else
            {
                await userTg.AnswerCallbackQueryAsync(cbId, "✅ Сиз аллақачон канал обуначисисиз!", ct);
            }
            await SendMainMenuAsync(userTg, msgChatId, fromId == _cfg.OwnerChatId, ct);
            return;
        }
        if (data == "ref:top")
        {
            await userTg.AnswerCallbackQueryAsync(cbId, "🏆 Рейтинг юкланмоқда...", ct);
            await SendReferralLeaderboardAsync(userTg, msgChatId, ct);
            return;
        }
        if (data == "user:reply_admin")
        {
            _state.UserDialogs[fromId] = new UserDialogState { Mode = "murojaat" };
            await SaveStateAsync();
            await userTg.AnswerCallbackQueryAsync(cbId, "✍️ Хабарингизни ёзинг", ct);
            await userTg.SendMessageAsync(msgChatId,
                "✍️ <b>Админга жавобингизни юборинг</b> (матн, расм, видео ёки овозли хабар юборишингиз мумкин):",
                ct: ct);
            return;
        }
        if (data == "user:reply_ad")
        {
            _state.UserDialogs[fromId] = new UserDialogState { Mode = "reklama" };
            await SaveStateAsync();
            await userTg.AnswerCallbackQueryAsync(cbId, "📢 Жавобингизни ёзинг", ct);
            await userTg.SendMessageAsync(msgChatId,
                "📢 <b>Реклама бўлимига жавобингизни юборинг</b> (матн, расм, видео ёки чек юборишингиз мумкин — фақат админга махфий боради):",
                ct: ct);
            return;
        }

        if (fromId != _cfg.OwnerChatId)
        {
            await userTg.AnswerCallbackQueryAsync(cbId, "Фақат канал админи учун!", ct);
            return;
        }

        if (data.StartsWith("edit:"))
        {
            var draftId = data[5..];
            if (!_state.PendingDrafts.TryGetValue(draftId, out var editDraft))
            {
                await userTg.AnswerCallbackQueryAsync(cbId, "Эскирган ёки ўчирилган.", ct);
                return;
            }

            _state.UserDialogs[fromId] = new UserDialogState
            {
                Mode = "admin_edit",
                EditDraftId = draftId
            };
            await SaveStateAsync();

            var plainText = System.Net.WebUtility.HtmlDecode(
                System.Text.RegularExpressions.Regex.Replace(editDraft.FormattedHtml ?? "", @"<[^>]+>", "")).Trim();
            await userTg.AnswerCallbackQueryAsync(cbId, "✏️ Таҳрирлаш режими ёқилди", ct);
            await userTg.SendMessageAsync(msgChatId,
                "✏️ <b>Пост матнини таҳрирлаш</b>\n\n" +
                "Ҳозирги матн (босиб нусхалаб ўзгартиринг ёки янгидан ёзинг):\n\n" +
                $"<code>{Formatter.Esc(plainText)}</code>\n\n" +
                "💡 <i>Янги матнни шу ерга юборинг — медиа (расм/видео/GIF) сақланиб қолади, пастига @chusttumani_uz автоматик қўшилади.\nБекор қилиш: /cancel</i>",
                ct: ct);
            return;
        }

        if (data.StartsWith("reply:") || data.StartsWith("replyad:"))
        {
            bool isAdReply = data.StartsWith("replyad:");
            var rParts = data.Split(':', 3);
            if (rParts.Length >= 2 && long.TryParse(rParts[1], out var targetUid) && targetUid != 0)
            {
                string label = _state.KnownUserNames.TryGetValue(targetUid, out var kn) ? $"{kn} (ID:{targetUid})" : $"ID:{targetUid}";
                if (rParts.Length == 3 && _state.PendingDrafts.TryGetValue(rParts[2], out var rd))
                    label = rd.SenderInfo;

                _state.UserDialogs[fromId] = new UserDialogState
                {
                    Mode = "admin_reply",
                    ReplyTargetUserId = targetUid,
                    ReplyTargetLabel = label,
                    ReplyIsAd = isAdReply
                };
                await SaveStateAsync();
                await userTg.AnswerCallbackQueryAsync(cbId, "💬 Жавоб ёзиш режими ёқилди", ct);
                await userTg.SendMessageAsync(msgChatId,
                    $"💬 <b>Аноним жавоб ёзиш</b>\n" +
                    $"• Кимга: <b>{Formatter.Esc(label)}</b>\n\n" +
                    "Энди матн, расм, видео ёки овозли хабар юборинг — бот уни <b>аноним</b> (шахсий аккаунтингизни кўрсатмасдан) етказади.\n" +
                    "Бекор қилиш: /cancel",
                    protectContent: true,
                    ct: ct);
            }
            return;
        }

        if (data.StartsWith("pub:") || data.StartsWith("pubad:") || data.StartsWith("pubsign:") || data.StartsWith("pubfast:") || data.StartsWith("pubwm:") || data.StartsWith("pubprot:") || data.StartsWith("pubwmprot:"))
        {
            var parts = data.Split(':', 2);
            var action = parts[0];
            var draftId = parts[1];

            if (!_state.PendingDrafts.TryGetValue(draftId, out var draft))
            {
                await userTg.AnswerCallbackQueryAsync(cbId, "Эскирган ёки ўчирилган.", ct);
                return;
            }

            if (action == "pubsign" && draft.SenderUserId != 0)
            {
                var creditName = string.IsNullOrWhiteSpace(draft.SenderDisplayName) ? "Обуначимиз" : draft.SenderDisplayName;
                if (!draft.FormattedHtml.Contains("👤 Юборди:"))
                {
                    var handle = "@" + _cfg.ChannelUsername.TrimStart('@');
                    int idx = draft.FormattedHtml.LastIndexOf(handle, StringComparison.OrdinalIgnoreCase);
                    string creditHtml = $"<i>👤 Юборди: {Formatter.Esc(creditName)}</i>\n\n";
                    draft.FormattedHtml = idx >= 0
                        ? draft.FormattedHtml.Insert(idx, creditHtml)
                        : $"{draft.FormattedHtml}\n\n{creditHtml.Trim()}";
                }
            }

            bool applyWatermark = action is "pubwm" or "pubwmprot" || ((action is "pub" or "pubsign") && !draft.IsOwnerForward && draft.Kind != "reklama");
            bool protectContent = action is "pubprot" or "pubwmprot";
            bool fastZeroDownload = action is "pubfast" or "pubprot";

            if (applyWatermark && (draft.VideoFileId is not null || draft.AnimationFileId is not null))
                await userTg.AnswerCallbackQueryAsync(cbId, "💧 Видеога ҳаракатланувчи водяной знак қўйилмоқда...", ct);
            else
                await userTg.AnswerCallbackQueryAsync(cbId, "📤 Каналга жойланмоқда...", ct);

            long? postedId = await PublishDraftToChannelAsync(userTg, channelTg, draft, fastZeroDownload, applyWatermark, protectContent, ct);
            if (postedId.HasValue)
            {
                _state.PendingDrafts.Remove(draftId);
                _state.TotalPublished++;
                _state.TodayPublishedCount++;
                await SaveStateAsync();
                await userTg.EditMessageReplyMarkupAsync(msgChatId, msgId, null, ct);
                var postUrl = $"https://t.me/{_cfg.ChannelUsername}/{postedId.Value}";
                string badges = (draft.Kind == "reklama" ? "📢 Реклама " : "") + (applyWatermark ? "💧 Водяной знак " : "") + (protectContent ? "🔒 Ҳимояланган " : "") + (fastZeroDownload && !applyWatermark ? "⚡ Нусха (юкламасдан) " : "");
                await userTg.SendMessageAsync(msgChatId, $"✅ Пост каналга чиқарилди ({badges.Trim()}):\n{postUrl}", ct: ct);

                if (draft.Kind == "reklama" && draft.SenderUserId != 0 && draft.SenderUserId != _cfg.OwnerChatId)
                {
                    await userTg.SendMessageAsync(draft.SenderUserId,
                        $"✅ <b>Сизнинг реклама / эълонингиз «{Formatter.Esc(_cfg.ChannelTitle)}» каналига жойланди!</b>\n\n🔗 Кўриш: {postUrl}\n\n<i>Ҳамкорлик учун раҳмат!</i>",
                        ct: ct);
                }
            }
            else
            {
                await userTg.SendMessageAsync(msgChatId, "❌ Юборишда хатолик юз берди.", ct: ct);
            }
            return;
        }

        if (data.StartsWith("rej:") || data.StartsWith("rejad:"))
        {
            bool notifyAdClient = data.StartsWith("rejad:");
            var draftId = data[(data.IndexOf(':') + 1)..];
            if (_state.PendingDrafts.TryGetValue(draftId, out var rejDraft))
            {
                _state.PendingDrafts.Remove(draftId);
                await SaveStateAsync();
                if (notifyAdClient && rejDraft.SenderUserId != 0 && rejDraft.SenderUserId != _cfg.OwnerChatId)
                {
                    await userTg.SendMessageAsync(rejDraft.SenderUserId,
                        $"ℹ️ <b>Сизнинг реклама / эълон сўровингиз ҳозирча қабул қилинмади.</b>\nБошқа таклифингиз бўлса, исталган вақтда шу бот орқали ёзишингиз мумкин.",
                        ct: ct);
                }
            }
            await userTg.EditMessageReplyMarkupAsync(msgChatId, msgId, null, ct);
            await userTg.AnswerCallbackQueryAsync(cbId, notifyAdClient ? "❌ Рад этилди (хабар кетди)" : "❌ Рад этилди", ct);
        }
        else if (data.StartsWith("ban:"))
        {
            var draftId = data[4..];
            if (_state.PendingDrafts.TryGetValue(draftId, out var draft))
            {
                if (draft.SenderUserId != 0 && draft.SenderUserId != _cfg.OwnerChatId)
                {
                    _state.BannedUserIds.Add(draft.SenderUserId);
                    _state.TotalBlockedSpam++;
                }
                _state.PendingDrafts.Remove(draftId);
                await SaveStateAsync();
                await userTg.EditMessageReplyMarkupAsync(msgChatId, msgId, null, ct);
                await userTg.AnswerCallbackQueryAsync(cbId, "🚫 Спамер блокланди!", ct);
                await userTg.SendMessageAsync(msgChatId, $"🚫 Фойдаланувчи <code>{draft.SenderUserId}</code> блокланди (очиш: /unban {draft.SenderUserId}).", ct: ct);
            }
        }
        else if (data == "adm:fetch")
        {
            await userTg.AnswerCallbackQueryAsync(cbId, "🔄 Манбалар текширилмоқда...", ct);
            int c = await RunScrapeCycleAsync(userTg, channelTg, scraper, forceAutoPost: _cfg.AutoPostOfficial, maxToPublish: 2, ignoreQuietHours: true, ct: ct);
            await userTg.SendMessageAsync(msgChatId, $"✅ Янги ишлов берилган хабарлар: <b>{c}</b>", ct: ct);
        }
        else if (data == "adm:digest")
        {
            await userTg.AnswerCallbackQueryAsync(cbId, "🌤 Дайжест чиқарилмоқда...", ct);
            await PublishDigestAsync(channelTg, scraper);
            await userTg.SendMessageAsync(msgChatId, "✅ Бугунги об-ҳаво ва валюта курслари каналга жойланди!", ct: ct);
        }
        else if (data == "adm:poll")
        {
            await userTg.AnswerCallbackQueryAsync(cbId, "📊 Сўровнома чиқарилмоқда...", ct);
            var pid = await PublishNextCommunityPollAsync(channelTg, ct);
            await userTg.SendMessageAsync(msgChatId, pid.HasValue ? "✅ Янги Чуст сўровномаси каналга чиқарилди!" : "❌ Хатолик юз берди.", ct: ct);
        }
        else if (data == "adm:wisdom")
        {
            await userTg.AnswerCallbackQueryAsync(cbId, "🌿 Ибратли пост тайёрланмоқда...", ct);
            var wHtml = Formatter.FormatWisdomPost(_state.NextWisdomIndex, _cfg);
            _state.NextWisdomIndex = (_state.NextWisdomIndex + 1) % Formatter.WisdomReminders.Length;
            _state.LastWisdomDateUtc5 = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(5)).ToString("yyyy-MM-dd");
            await SendDraftToOwnerAsync(userTg, new PendingDraft
            {
                Id = Guid.NewGuid().ToString("N")[..8],
                Kind = "wisdom",
                FormattedHtml = wHtml,
                SenderInfo = "🌿 Кунлик ибрат / эслатма"
            }, ct);
            await SaveStateAsync();
        }
        else if (data == "adm:growth_post")
        {
            await userTg.AnswerCallbackQueryAsync(cbId, "📣 Таклиф пости тайёрланмоқда...", ct);
            await SendDraftToOwnerAsync(userTg, new PendingDraft
            {
                Id = Guid.NewGuid().ToString("N")[..8],
                Kind = "growth",
                FormattedHtml = Formatter.FormatGrowthInvitePost(_cfg),
                SenderInfo = "📣 Ўсиш ва дўстларни таклиф қилиш пости"
            }, ct);
            await SaveStateAsync();
        }
        else if (data == "adm:inbox_users")
        {
            var userDrafts = _state.PendingDrafts.Values
                .Where(d => d.SenderUserId != 0)
                .OrderBy(d => d.CreatedAtUtc)
                .ToList();
            await userTg.AnswerCallbackQueryAsync(cbId, $"👤 Обуначилардан: {userDrafts.Count} та", ct);
            if (userDrafts.Count == 0)
            {
                await userTg.SendMessageAsync(msgChatId,
                    "👤 <b>Обуначилардан келган хабарлар:</b>\n\nҲозирча янги кўрилмаган мурожаат йўқ. Бирор обуначи ёзиши билан дарҳол алоҳида «👤 ОБУНАЧИ ЮБОРДИ» белгиси ва «💬 Жавоб ёзиш» тугмаси билан шу ерга келади.",
                    ct: ct);
            }
            else
            {
                await userTg.SendMessageAsync(msgChatId, $"👤 <b>Обуначилардан кутилаётган хабарлар ({userDrafts.Count} та):</b>", ct: ct);
                foreach (var ud in userDrafts.Take(10))
                {
                    await SendDraftToOwnerAsync(userTg, ud, ct);
                    await Task.Delay(350, ct);
                }
            }
        }
        else if (data == "adm:gif_post")
        {
            await userTg.AnswerCallbackQueryAsync(cbId, "🎞 Чуст GIF тайёрланмоқда...", ct);
            int idx = _state.TotalPublished % Formatter.PatrioticGifPresets.Length;
            var gifPath = Path.Combine(ProjectDir, "assets", "gifs", Formatter.PatrioticGifPresets[idx].FileName);
            if (!File.Exists(gifPath))
            {
                await userTg.SendMessageAsync(msgChatId, "⚠️ GIF файли топилмади.", ct: ct);
            }
            else
            {
                await SendDraftToOwnerAsync(userTg, new PendingDraft
                {
                    Id = Guid.NewGuid().ToString("N")[..8],
                    Kind = "gif",
                    FormattedHtml = Formatter.FormatPatrioticGifCaption(idx, _cfg),
                    LocalGifPath = gifPath,
                    IsGif = true,
                    SenderInfo = "🎞 Чуст / Ватан GIF"
                }, ct);
                await SaveStateAsync();
            }
        }
        else if (data == "adm:clear_drafts")
        {
            var staleIds = _state.PendingDrafts.Values
                .Where(d => d.Kind == "news" && d.SenderUserId == 0)
                .Select(d => d.Id)
                .ToList();
            foreach (var sid in staleIds)
                _state.PendingDrafts.Remove(sid);
            await SaveStateAsync();
            await userTg.AnswerCallbackQueryAsync(cbId, $"🧹 {staleIds.Count} та эски бот черновики тозаланди!", ct);
            await userTg.SendMessageAsync(msgChatId, $"🧹 <b>{staleIds.Count} та</b> бот топган эски черновик тозаланди (обуначилар мурожаатлари сақлаб қолинди).", ct: ct);
        }
        else if (data == "adm:toggle_auto")
        {
            _cfg.AutoPostOfficial = !_cfg.AutoPostOfficial;
            _cfg.AutoPostRegionalNews = _cfg.AutoPostOfficial;
            await SaveConfigAsync();
            await userTg.AnswerCallbackQueryAsync(cbId,
                _cfg.AutoPostOfficial
                    ? "✅ Бот янгиликлари АВТО-ТАСДИҚ ЁҚИЛДИ (обуначилар — фақат админ орқали!)"
                    : "📝 Бот янгиликлари РУЧНОЙ тасдиқлашга ўтказилди", ct);
            await SendAdminPanelAsync(userTg, msgChatId, ct);
        }
    }

    private static async Task<long?> PublishPatrioticGifAsync(TelegramClient channelTg, int presetIndex, CancellationToken ct = default)
    {
        var preset = Formatter.PatrioticGifPresets[Math.Abs(presetIndex) % Formatter.PatrioticGifPresets.Length];
        var gifPath = Path.Combine(ProjectDir, "assets", "gifs", preset.FileName);
        if (!File.Exists(gifPath))
        {
            Console.Error.WriteLine($"[GIF MISSING] {gifPath}");
            return null;
        }
        var caption = Formatter.FormatPatrioticGifCaption(presetIndex, _cfg);
        var msgId = await channelTg.SendAnimationAsync(ChannelTarget, gifPath, caption, ct: ct);
        if (msgId.HasValue)
        {
            _state.TotalPublished++;
            await SaveStateAsync();
            Console.WriteLine($"[PATRIOTIC GIF PUBLISHED] {preset.FileName} -> msg_id={msgId.Value}");
        }
        return msgId;
    }

    private static async Task ApproveAllPendingBotDraftsAsync(TelegramClient userTg, TelegramClient channelTg, CancellationToken ct = default)
    {
        var botDrafts = _state.PendingDrafts.Values
            .Where(d => d.SenderUserId == 0 && d.Kind == "news")
            .OrderBy(d => d.CreatedAtUtc)
            .ToList();

        var seenUrls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenTextHashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int published = 0;
        int skippedDupes = 0;

        foreach (var d in botDrafts)
        {
            // Deduplicate by original URL in SenderInfo and by normalized text hash
            var urlM = System.Text.RegularExpressions.Regex.Match(d.SenderInfo ?? "", @"https?://t\.me/\S+[^\)]");
            if (urlM.Success && !seenUrls.Add(urlM.Value.TrimEnd(')')))
            {
                _state.PendingDrafts.Remove(d.Id);
                skippedDupes++;
                continue;
            }

            // Strip old repetitive "Манба: ..." footer & repeated emoji placeholders from legacy drafts
            var cleanedHtml = System.Text.RegularExpressions.Regex.Replace(
                d.FormattedHtml ?? "",
                @"\n*<i>Манба:[^<]*</i>",
                "",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            cleanedHtml = System.Text.RegularExpressions.Regex.Replace(
                cleanedHtml,
                @"(&#128526;|&#128204;|&#128293;|&#128153;|❤️‍&#128293;|⚙️\s*){3,}",
                "");
            cleanedHtml = System.Text.RegularExpressions.Regex.Replace(cleanedHtml, @"\n{3,}", "\n\n").Trim();

            var plainHash = SourceScraper.ComputeContentHash(System.Text.RegularExpressions.Regex.Replace(cleanedHtml, @"<[^>]+>", ""));
            if (!seenTextHashes.Add(plainHash))
            {
                _state.PendingDrafts.Remove(d.Id);
                skippedDupes++;
                continue;
            }

            d.FormattedHtml = cleanedHtml;
            var postedId = await PublishDraftToChannelAsync(userTg, channelTg, d, fastZeroDownload: false, applyWatermark: true, protectContent: false, ct: ct);
            if (postedId.HasValue)
            {
                published++;
                _state.TotalPublished++;
                Console.WriteLine($"[APPROVE ALL OK #{published}] id={d.Id} -> msg_id={postedId.Value}");
            }
            else
            {
                Console.Error.WriteLine($"[APPROVE ALL FAIL] id={d.Id} sender={d.SenderInfo}");
            }

            _state.PendingDrafts.Remove(d.Id);
            await SaveStateAsync();
            await Task.Delay(2600, ct);
        }

        Console.WriteLine($"[APPROVE ALL DONE] published={published} skipped_dupes={skippedDupes} remaining_drafts={_state.PendingDrafts.Count}");
    }

    private static async Task ConfirmReferralAsync(TelegramClient userTg, long newUserId, long inviterId, CancellationToken ct)
    {
        _state.PendingReferrers.Remove(newUserId);
        _state.ConfirmedReferrals[newUserId] = inviterId;
        int newCount = _state.ReferralCounts.GetValueOrDefault(inviterId) + 1;
        _state.ReferralCounts[inviterId] = newCount;
        await SaveStateAsync();

        var joinerName = _state.KnownUserNames.TryGetValue(newUserId, out var jn) ? jn : "Янги обуначи";
        await userTg.SendMessageAsync(inviterId,
            $"🎉 <b>Табриклаймиз!</b>\n\n" +
            $"Сизнинг таклифингиз орқали <b>{Formatter.Esc(joinerName)}</b> (@{Formatter.Esc(_cfg.ChannelUsername)}) каналига обуна бўлди!\n" +
            $"📊 Жами тасдиқланган таклифларингиз: <b>{newCount} та</b>",
            ct: ct);
    }

    private static async Task SendReferralCardAsync(TelegramClient userTg, long chatId, CancellationToken ct)
    {
        var bot = _cfg.BotUsername.TrimStart('@');
        var link = $"https://t.me/{bot}?start=ref_{chatId}";
        int myCount = _state.ReferralCounts.GetValueOrDefault(chatId);
        var shareText = Uri.EscapeDataString($"Чуст туманининг энг тезкор хабарлари, сув/свет/газ эълонлари ва жонли видеолари шу ерда! 👇");
        var shareUrl = Uri.EscapeDataString(link);

        await userTg.SendMessageAsync(chatId,
            $"👥 <b>Дўстларни таклиф қилиш — «{Formatter.Esc(_cfg.ChannelTitle)}»</b>\n\n" +
            $"Сизнинг шахсий таклиф ҳаволангиз (босиб нусхаланг):\n<code>{Formatter.Esc(link)}</code>\n\n" +
            $"📊 <b>Сиз таклиф қилган обуначилар:</b> <b>{myCount} та</b>\n\n" +
            "<blockquote>💡 Ҳаволани оила, маҳалла ва синфдошлар гуруҳларига юборинг. Ҳар бир обуна бўлган дўстингиз автоматик ҳисобланади — энг фаол иштирокчилар учун совғалар ва бепул рекламалар берилади!</blockquote>",
            replyMarkup: new
            {
                inline_keyboard = new object[][]
                {
                    new object[] { new { text = "📲 Дўстларга юбориш", url = $"https://t.me/share/url?url={shareUrl}&text={shareText}" } },
                    new object[] { new { text = "🏆 Топ таклиф қилувчилар", callback_data = "ref:top" } }
                }
            },
            ct: ct);
    }

    private static async Task SendReferralLeaderboardAsync(TelegramClient userTg, long chatId, CancellationToken ct)
    {
        var top = _state.ReferralCounts
            .Where(kv => kv.Value > 0)
            .OrderByDescending(kv => kv.Value)
            .Take(10)
            .ToList();

        if (top.Count == 0)
        {
            await userTg.SendMessageAsync(chatId,
                "🏆 <b>Топ таклиф қилувчилар рейтинги</b>\n\nҲозирча биринчи ўрин бўш! Шахсий ҳаволангизни дўстларингизга юбориб биринчи бўлинг 👇",
                ct: ct);
            return;
        }

        var sb = new StringBuilder();
        sb.AppendLine($"🏆 <b>«{Formatter.Esc(_cfg.ChannelTitle)}» — Топ таклиф қилувчилар:</b>\n");
        string[] medals = ["🥇", "🥈", "🥉"];
        for (int i = 0; i < top.Count; i++)
        {
            var (uid, cnt) = (top[i].Key, top[i].Value);
            var name = _state.KnownUserNames.TryGetValue(uid, out var n) ? n : $"Иштирокчи #{uid % 10000}";
            var prefix = i < medals.Length ? medals[i] : $"{i + 1}.";
            sb.AppendLine($"{prefix} <b>{Formatter.Esc(name)}</b> — <code>{cnt}</code> та дўст");
        }
        sb.AppendLine($"\n📊 Жами таклиф орқали қўшилганлар: <b>{_state.ConfirmedReferrals.Count} та</b>");
        await userTg.SendMessageAsync(chatId, sb.ToString(), ct: ct);
    }

    private static async Task<long?> PublishDraftToChannelAsync(
        TelegramClient userTg,
        TelegramClient channelTg,
        PendingDraft draft,
        bool fastZeroDownload,
        bool applyWatermark,
        bool protectContent,
        CancellationToken ct)
    {
        var wmEngine = applyWatermark ? _wm : null;
        var wmHandle = applyWatermark ? _cfg.ChannelUsername : null;
        bool hasMedia = draft.PhotoFileId is not null || draft.VideoFileId is not null || draft.AnimationFileId is not null || draft.AudioFileId is not null;

        // Ultra-fast zero-download hidden-source copy via native Telegram copyMessage!
        if (fastZeroDownload && !applyWatermark && draft.SourceChatId != 0 && draft.SourceMessageId != 0 && ReferenceEquals(userTg, channelTg) && hasMedia)
        {
            var copied = await channelTg.CopyMessageAsync(ChannelTarget, draft.SourceChatId, draft.SourceMessageId, draft.FormattedHtml, protectContent, ct);
            if (copied.HasValue) return copied;
        }

        if (!string.IsNullOrEmpty(draft.PhotoFileId))
        {
            var photoRef = applyWatermark || !ReferenceEquals(userTg, channelTg)
                ? (await ResolveBotFileUrlAsync(userTg, _cfg.BotToken, draft.PhotoFileId, ct) ?? draft.PhotoFileId)
                : draft.PhotoFileId;
            return await channelTg.SendPhotoAsync(ChannelTarget, photoRef, draft.FormattedHtml, watermark: wmEngine, watermarkHandle: wmHandle, protectContent: protectContent, ct: ct);
        }

        if (!string.IsNullOrEmpty(draft.VideoFileId))
        {
            var videoRef = applyWatermark || !ReferenceEquals(userTg, channelTg)
                ? (await ResolveBotFileUrlAsync(userTg, _cfg.BotToken, draft.VideoFileId, ct) ?? draft.VideoFileId)
                : draft.VideoFileId;
            return await channelTg.SendVideoAsync(ChannelTarget, videoRef, draft.FormattedHtml, watermark: wmEngine, watermarkHandle: wmHandle, protectContent: protectContent, ct: ct);
        }

        if (!string.IsNullOrEmpty(draft.AnimationFileId))
        {
            var animRef = applyWatermark || !ReferenceEquals(userTg, channelTg)
                ? (await ResolveBotFileUrlAsync(userTg, _cfg.BotToken, draft.AnimationFileId, ct) ?? draft.AnimationFileId)
                : draft.AnimationFileId;
            return await channelTg.SendAnimationAsync(ChannelTarget, animRef, draft.FormattedHtml, watermark: wmEngine, watermarkHandle: wmHandle, protectContent: protectContent, ct: ct);
        }

        if (!string.IsNullOrEmpty(draft.AudioFileId))
        {
            var audRef = applyWatermark || !ReferenceEquals(userTg, channelTg)
                ? (await ResolveBotFileUrlAsync(userTg, _cfg.BotToken, draft.AudioFileId, ct) ?? draft.AudioFileId)
                : draft.AudioFileId;
            return await channelTg.SendAudioAsync(ChannelTarget, audRef, draft.FormattedHtml, watermark: wmEngine, watermarkHandle: wmHandle, protectContent: protectContent, ct: ct);
        }

        if (!string.IsNullOrEmpty(draft.VoiceFileId))
        {
            return await channelTg.SendVoiceAsync(ChannelTarget, draft.VoiceFileId, draft.FormattedHtml, protectContent: protectContent, ct: ct);
        }

        if (!string.IsNullOrEmpty(draft.VideoNoteFileId))
        {
            return await channelTg.SendVideoNoteAsync(ChannelTarget, draft.VideoNoteFileId, protectContent: protectContent, ct: ct);
        }

        if (!string.IsNullOrEmpty(draft.LocalGifPath) && File.Exists(draft.LocalGifPath))
        {
            return await channelTg.SendAnimationAsync(ChannelTarget, draft.LocalGifPath, draft.FormattedHtml, protectContent: protectContent, ct: ct);
        }

        if (!string.IsNullOrEmpty(draft.VoiceUrl))
            return await channelTg.SendVoiceAsync(ChannelTarget, draft.VoiceUrl, draft.FormattedHtml, protectContent: protectContent, ct: ct);

        if (!string.IsNullOrEmpty(draft.VideoUrl))
        {
            var vidPosted = draft.IsGif
                ? await channelTg.SendAnimationAsync(ChannelTarget, draft.VideoUrl, draft.FormattedHtml, watermark: _wm, watermarkHandle: wmHandle, protectContent: protectContent, ct: ct)
                : await channelTg.SendVideoAsync(ChannelTarget, draft.VideoUrl, draft.FormattedHtml, watermark: _wm, watermarkHandle: wmHandle, protectContent: protectContent, ct: ct);
            if (vidPosted.HasValue) return vidPosted;
            // Fallback to photo or text if expired CDN video URL fails download
            if (draft.PhotoUrls.Count >= 2)
                return await channelTg.SendMediaGroupFromUrlsAsync(ChannelTarget, draft.PhotoUrls, draft.FormattedHtml, watermark: wmEngine, watermarkHandle: wmHandle, protectContent: protectContent, ct: ct);
            if (draft.PhotoUrls.Count == 1)
                return await channelTg.SendPhotoAsync(ChannelTarget, draft.PhotoUrls[0], draft.FormattedHtml, watermark: wmEngine, watermarkHandle: wmHandle, protectContent: protectContent, ct: ct);
            return await channelTg.SendMessageAsync(ChannelTarget, draft.FormattedHtml, protectContent: protectContent, ct: ct);
        }

        if (draft.PhotoUrls.Count >= 2)
        {
            var grp = await channelTg.SendMediaGroupFromUrlsAsync(ChannelTarget, draft.PhotoUrls, draft.FormattedHtml, watermark: wmEngine, watermarkHandle: wmHandle, protectContent: protectContent, ct: ct);
            if (grp.HasValue) return grp;
        }

        if (draft.PhotoUrls.Count >= 1)
        {
            var ph = await channelTg.SendPhotoAsync(ChannelTarget, draft.PhotoUrls[0], draft.FormattedHtml, watermark: wmEngine, watermarkHandle: wmHandle, protectContent: protectContent, ct: ct);
            if (ph.HasValue) return ph;
        }

        object? postMarkup = draft.Kind == "growth" ? Formatter.BuildGrowthInviteKeyboard(_cfg) : null;
        return await channelTg.SendMessageAsync(ChannelTarget, draft.FormattedHtml, replyMarkup: postMarkup, protectContent: protectContent, ct: ct);
    }

    private static async Task SendOwnerForwardControlsAsync(TelegramClient userTg, long chatId, PendingDraft draft, CancellationToken ct)
    {
        var hasMedia = draft.PhotoFileId is not null || draft.VideoFileId is not null || draft.AnimationFileId is not null || draft.AudioFileId is not null || draft.VoiceFileId is not null || draft.VideoNoteFileId is not null;
        var ownerRows = new List<object[]>
        {
            new object[]
            {
                new { text = "⚡ Жойлаш (юкламасдан / манбасиз)", callback_data = $"pubfast:{draft.Id}" }
            }
        };
        if (hasMedia)
        {
            ownerRows.Add(new object[]
            {
                new { text = "💧 Водяной знак билан (TG + @chusttumani_uz)", callback_data = $"pubwm:{draft.Id}" }
            });
            ownerRows.Add(new object[]
            {
                new { text = "🔒 Ҳимоялаб", callback_data = $"pubprot:{draft.Id}" },
                new { text = "💧🔒 Водяной знак + Ҳимоя", callback_data = $"pubwmprot:{draft.Id}" }
            });
        }
        else
        {
            ownerRows.Add(new object[]
            {
                new { text = "🔒 Нусхалашдан ҳимоялаб жойлаш", callback_data = $"pubprot:{draft.Id}" }
            });
        }
        ownerRows.Add(new object[]
        {
            new { text = "✏️ Матнни таҳрирлаш", callback_data = $"edit:{draft.Id}" },
            new { text = "❌ Бекор қилиш", callback_data = $"rej:{draft.Id}" }
        });

        await userTg.SendMessageAsync(chatId,
            $"📤 <b>Каналга қандай жойлаймиз?</b>\n\n<blockquote>{draft.FormattedHtml}</blockquote>",
            replyMarkup: new { inline_keyboard = ownerRows },
            ct: ct);
    }

    private static async Task SendDraftToOwnerAsync(TelegramClient userTg, PendingDraft draft, CancellationToken ct)
    {
        _state.PendingDrafts[draft.Id] = draft;
        bool isFromSubscriber = draft.SenderUserId != 0 && draft.SenderUserId != _cfg.OwnerChatId;
        bool isAd = isFromSubscriber && draft.Kind == "reklama";

        var rows = new List<object[]>();
        if (isAd)
        {
            rows.Add(new object[]
            {
                new { text = "✅ Каналга жойлаш", callback_data = $"pubad:{draft.Id}" },
                new { text = "💬 Жавоб ёзиш", callback_data = $"replyad:{draft.SenderUserId}:{draft.Id}" }
            });
            rows.Add(new object[]
            {
                new { text = "✏️ Таҳрирлаш", callback_data = $"edit:{draft.Id}" },
                new { text = "💧 Водяной знак б-н", callback_data = $"pubwm:{draft.Id}" }
            });
            rows.Add(new object[]
            {
                new { text = "🔒 Ҳимоялаб", callback_data = $"pubprot:{draft.Id}" },
                new { text = "❌ Рад этиш", callback_data = $"rejad:{draft.Id}" },
                new { text = "🚫 Блок", callback_data = $"ban:{draft.Id}" }
            });
        }
        else if (isFromSubscriber)
        {
            rows.Add(new object[]
            {
                new { text = "✅ Каналга жойлаш", callback_data = $"pub:{draft.Id}" },
                new { text = "💬 Жавоб ёзиш", callback_data = $"reply:{draft.SenderUserId}:{draft.Id}" }
            });
            rows.Add(new object[]
            {
                new { text = "✏️ Таҳрирлаш", callback_data = $"edit:{draft.Id}" },
                new { text = "✍️ Обуначи номи б-н", callback_data = $"pubsign:{draft.Id}" }
            });
            rows.Add(new object[]
            {
                new { text = "🔒 Ҳимоялаб", callback_data = $"pubwmprot:{draft.Id}" },
                new { text = "❌ Рад этиш", callback_data = $"rej:{draft.Id}" },
                new { text = "🚫 Блок", callback_data = $"ban:{draft.Id}" }
            });
        }
        else
        {
            rows.Add(new object[]
            {
                new { text = "✅ Каналга жойлаш", callback_data = $"pub:{draft.Id}" },
                new { text = "🔒 Ҳимоялаб жойлаш", callback_data = $"pubwmprot:{draft.Id}" }
            });
            rows.Add(new object[]
            {
                new { text = "✏️ Таҳрирлаш", callback_data = $"edit:{draft.Id}" },
                new { text = "❌ Рад этиш", callback_data = $"rej:{draft.Id}" }
            });
        }
        var buttons = new { inline_keyboard = rows };

        var uzTime = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(5)).ToString("HH:mm");
        string originBadge = isAd
            ? "📢 <b>РЕКЛАМА / ЭЪЛОН (Обуначидан — махфий)</b>"
            : isFromSubscriber
                ? "👤 <b>ОБУНАЧИ ЮБОРДИ (Шахсий мурожаат)</b>"
                : "🤖 <b>БОТ ТОПДИ (Авто-манба)</b>";
        string mediaTag = draft.VideoUrl != null || draft.VideoFileId != null ? " [🎥 ВИДЕО]"
            : draft.LocalGifPath != null || draft.AnimationFileId != null || draft.IsGif ? " [🎞 GIF]"
            : draft.VoiceFileId != null || draft.VoiceUrl != null ? " [🎙 ОВОЗЛИ]"
            : draft.AudioFileId != null ? " [🎵 АУДИО]"
            : "";
        string privacyNote = isFromSubscriber
            ? $"\n🔒 <i>Махфий ({uzTime}): фақат сиз кўрасиз, профилингиз ёпиқ.</i>"
            : "";
        var preview = $"{originBadge}{mediaTag}{privacyNote}\n• <i>{Formatter.Esc(draft.SenderInfo)}</i>\n──────────────\n{draft.FormattedHtml}";
        bool protectOwnerCard = isFromSubscriber;

        if (!string.IsNullOrEmpty(draft.LocalGifPath) && File.Exists(draft.LocalGifPath))
            await userTg.SendAnimationAsync(_cfg.OwnerChatId, draft.LocalGifPath, preview, buttons, protectContent: protectOwnerCard, ct: ct);
        else if (!string.IsNullOrEmpty(draft.PhotoFileId))
            await userTg.SendPhotoAsync(_cfg.OwnerChatId, draft.PhotoFileId, preview, buttons, protectContent: protectOwnerCard, ct: ct);
        else if (!string.IsNullOrEmpty(draft.VideoFileId))
            await userTg.SendVideoAsync(_cfg.OwnerChatId, draft.VideoFileId, preview, buttons, protectContent: protectOwnerCard, ct: ct);
        else if (!string.IsNullOrEmpty(draft.AnimationFileId))
            await userTg.SendAnimationAsync(_cfg.OwnerChatId, draft.AnimationFileId, preview, buttons, protectContent: protectOwnerCard, ct: ct);
        else if (!string.IsNullOrEmpty(draft.VoiceFileId))
            await userTg.SendVoiceAsync(_cfg.OwnerChatId, draft.VoiceFileId, preview, buttons, protectContent: protectOwnerCard, ct: ct);
        else if (!string.IsNullOrEmpty(draft.AudioFileId))
            await userTg.SendAudioAsync(_cfg.OwnerChatId, draft.AudioFileId, preview, buttons, protectContent: protectOwnerCard, ct: ct);
        else if (!string.IsNullOrEmpty(draft.VideoNoteFileId))
        {
            await userTg.SendVideoNoteAsync(_cfg.OwnerChatId, draft.VideoNoteFileId, protectContent: protectOwnerCard, ct: ct);
            await userTg.SendMessageAsync(_cfg.OwnerChatId, preview, buttons, protectContent: protectOwnerCard, ct: ct);
        }
        else if (!string.IsNullOrEmpty(draft.VoiceUrl))
            await userTg.SendVoiceAsync(_cfg.OwnerChatId, draft.VoiceUrl, preview, buttons, protectContent: protectOwnerCard, ct: ct);
        else if (draft.PhotoUrls.Count > 0)
            await userTg.SendPhotoAsync(_cfg.OwnerChatId, draft.PhotoUrls[0], preview, buttons, protectContent: protectOwnerCard, ct: ct);
        else
            await userTg.SendMessageAsync(_cfg.OwnerChatId, preview, buttons, protectContent: protectOwnerCard, ct: ct);
    }

    private static async Task SendMainMenuAsync(TelegramClient userTg, long chatId, bool isOwner, CancellationToken ct)
    {
        var rows = new List<object[]>
        {
            new object[] { new { text = "📩 Мурожаат / Хабар юбориш" }, new { text = "🔍 Йўқолди / Топилди" } },
            new object[] { new { text = "👥 Дўстларни таклиф қилиш" }, new { text = "🌤 Об-ҳаво ва Валюта" } },
            new object[] { new { text = "📢 Реклама / Эълон бериш" } }
        };
        if (isOwner)
            rows[2] = new object[] { new { text = "📢 Реклама / Эълон бериш" }, new { text = "⚙️ Админ панел" } };

        var keyboard = new { keyboard = rows, resize_keyboard = true };

        await userTg.SendMessageAsync(chatId,
            $"🇺🇿 <b>Ассалому алайкум!</b>\n\n" +
            $"Бу <b>«{Formatter.Esc(_cfg.ChannelTitle)}»</b> (@{Formatter.Esc(_cfg.ChannelUsername)}) каналининг расмий боти.\n\n" +
            (isOwner
                ? "💡 <i>Админ сифатида исталган расм, видео, GIF ёки хабарни шу ерга переслать қилинг — бот уни юкламасдан ёки водяной знак/ҳимоя билан каналга жойлаб беради!</i>"
                : "Қуйидаги тугмалардан кераклисини танланг 👇"),
            replyMarkup: keyboard,
            ct: ct);
    }

    private static async Task SendAdminPanelAsync(TelegramClient userTg, long chatId, CancellationToken ct = default)
    {
        var modeText = _cfg.AutoPostOfficial
            ? $"🤖 Бот: АВТО ✅ (кунига макс. {_cfg.MaxBotPostsPerDay} та) | 👤 Одамлар: ЧЕКЛОВСИЗ"
            : "🤖 Бот: РУЧНОЙ 📝 | 👤 Одамлар: ФАҚАТ АДМИН ОРҚАЛИ";
        var wmStatus = _wm.HasFfmpeg ? "✅ Фото + Видео + GIF + Аудио" : "✅ Фото (FFmpeg йўқ)";
        int pendingNews = _state.PendingDrafts.Values.Count(d => d.Kind == "news" && d.SenderUserId == 0);
        int pendingUsers = _state.PendingDrafts.Values.Count(d => d.SenderUserId != 0);
        var inline = new
        {
            inline_keyboard = new[]
            {
                new[]
                {
                    new { text = $"👤 Обуначилар хабарлари ({pendingUsers})", callback_data = "adm:inbox_users" }
                },
                new[]
                {
                    new { text = _cfg.AutoPostOfficial ? "🤖 Бот авто-тасдиқ: ✅ ЁҚИҚ" : "🤖 Бот авто-тасдиқ: 📝 ЎЧИҚ", callback_data = "adm:toggle_auto" }
                },
                new[]
                {
                    new { text = "🔄 Янгиликларни йиғиш", callback_data = "adm:fetch" },
                    new { text = "📊 Сўровнома", callback_data = "adm:poll" }
                },
                new[]
                {
                    new { text = "🌤 Об-ҳаво/Валюта", callback_data = "adm:digest" },
                    new { text = "🎞 Чуст / Ватан GIF", callback_data = "adm:gif_post" }
                },
                new[]
                {
                    new { text = "🌿 Ибрат / Эслатма", callback_data = "adm:wisdom" },
                    new { text = "📣 Ўсиш / Таклиф пости", callback_data = "adm:growth_post" }
                },
                new[]
                {
                    new { text = "🏆 Таклиф рейтинги", callback_data = "ref:top" },
                    new { text = $"🧹 Бот черновиклари ({pendingNews})", callback_data = "adm:clear_drafts" }
                }
            }
        };

        await userTg.SendMessageAsync(chatId,
            $"⚙️ <b>АДМИН ПАНЕЛ — {Formatter.Esc(_cfg.ChannelTitle)} (v11 Cloud)</b>\n\n" +
            $"📢 Канал: @{Formatter.Esc(_cfg.ChannelUsername)}\n" +
            $"🤖 Бот кунлик лимити: <b>{_state.TodayBotPublishedCount} / {_cfg.MaxBotPostsPerDay} та</b> (одамлар & эълонлар чекловсиз!)\n" +
            $"🎯 Фильтр: <b>Долзарб (≤36 соат) | Анти-сиёсат ✅ | Анти-дубль ✅ | Маҳаллий + Green Card / Open Budget / Сенсация ✅</b>\n" +
            $"💧 Водяной знак: <b>{wmStatus}</b>\n" +
            $"🔁 Режим:\n<i>{modeText}</i>\n\n" +
            $"📬 <b>Навбатда:</b>\n" +
            $"• 👤 Обуначилардан: <b>{pendingUsers} та</b> (алоҳида!)\n" +
            $"• 🤖 Бот топган: <b>{pendingNews} та</b>\n\n" +
            $"📈 <b>Статистика:</b>\n" +
            $"• Жойланган постлар: <b>{_state.TotalPublished}</b> | 📊 Сўровномалар: <b>{_state.TotalPollsSent}</b>\n" +
            $"• 👥 Реферал орқали келганлар: <b>{_state.ConfirmedReferrals.Count} та</b>\n" +
            $"• 👤 Обуначилар мурожаатлари: <b>{_state.TotalCitizenSubmissions}</b> | 📢 Реклама: <b>{_state.TotalAdInquiries}</b>\n" +
            $"• 🛡 Блокланган спам (бот/муҳокама): <b>{_state.TotalBlockedSpam} / {_state.TotalGroupSpamDeleted}</b>\n\n" +
            "💡 <i>Обуначи хабарлари ҳеч қачон авто-жойланмайди — доим сизга алоҳида келади ва «💬 Жавоб ёзиш» орқали аноним жавоб беришингиз мумкин!</i>",
            replyMarkup: inline,
            ct: ct);
    }
}
