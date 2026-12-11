using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace NamanganXalqiBot;

public sealed class TelegramClient
{
    private readonly HttpClient _http;
    private readonly HttpClient _mediaHttp;
    private readonly string _baseUrl;

    public TelegramClient(string botToken)
    {
        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(120) };
        _mediaHttp = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        _mediaHttp.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/126.0.0.0 Safari/537.36");
        _mediaHttp.DefaultRequestHeaders.Referrer = new Uri("https://t.me/");
        _baseUrl = $"https://api.telegram.org/bot{botToken}";
    }

    public async Task<JsonDocument?> CallAsync(string method, object? payload = null, CancellationToken ct = default)
    {
        try
        {
            var url = $"{_baseUrl}/{method}";
            using var req = new HttpRequestMessage(HttpMethod.Post, url);
            if (payload is not null)
            {
                var json = JsonSerializer.Serialize(payload);
                req.Content = new StringContent(json, Encoding.UTF8, "application/json");
            }

            using var resp = await _http.SendAsync(req, ct);
            var body = await resp.Content.ReadAsStringAsync(ct);
            if (!resp.IsSuccessStatusCode)
            {
                Console.Error.WriteLine($"[TG ERR] {method} HTTP {(int)resp.StatusCode}: {body}");
                return null;
            }
            return JsonDocument.Parse(body);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            Console.Error.WriteLine($"[TG NET WARN] {method}: {ex.Message}");
            return null;
        }
    }

    private async Task<JsonDocument?> CallMultipartAsync(string method, MultipartFormDataContent form, CancellationToken ct = default)
    {
        try
        {
            var url = $"{_baseUrl}/{method}";
            using var resp = await _http.PostAsync(url, form, ct);
            var body = await resp.Content.ReadAsStringAsync(ct);
            if (!resp.IsSuccessStatusCode)
            {
                Console.Error.WriteLine($"[TG ERR] {method} (multipart) HTTP {(int)resp.StatusCode}: {body}");
                return null;
            }
            return JsonDocument.Parse(body);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            Console.Error.WriteLine($"[TG NET WARN] {method} (multipart): {ex.Message}");
            return null;
        }
    }

    public async Task<byte[]?> DownloadMediaBytesAsync(string url, long maxBytes, CancellationToken ct = default)
    {
        try
        {
            using var resp = await _mediaHttp.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!resp.IsSuccessStatusCode) return null;
            if (resp.Content.Headers.ContentLength is long len && len > maxBytes)
            {
                Console.WriteLine($"[MEDIA SKIP] Too large ({len / (1024 * 1024.0):0.1} MB): {url[..Math.Min(70, url.Length)]}");
                return null;
            }
            var bytes = await resp.Content.ReadAsByteArrayAsync(ct);
            if (bytes.Length == 0 || bytes.Length > maxBytes) return null;
            return bytes;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[MEDIA WARN] Download failed: {ex.Message}");
            return null;
        }
    }

    public Task<JsonDocument?> GetMeAsync(CancellationToken ct = default)
        => CallAsync("getMe", null, ct);

    public Task<JsonDocument?> GetUpdatesAsync(long offset, int timeoutSeconds = 20, CancellationToken ct = default)
        => CallAsync("getUpdates", new
        {
            offset,
            timeout = timeoutSeconds,
            allowed_updates = new[] { "message", "callback_query" }
        }, ct);

    public async Task<long?> CopyMessageAsync(
        object targetChatId,
        object fromChatId,
        long messageId,
        string? newCaptionHtml = null,
        bool protectContent = false,
        CancellationToken ct = default)
    {
        var payload = new Dictionary<string, object?>
        {
            ["chat_id"] = targetChatId,
            ["from_chat_id"] = fromChatId,
            ["message_id"] = messageId,
            ["protect_content"] = protectContent
        };
        if (newCaptionHtml is not null)
        {
            if (newCaptionHtml.Length > 1020) newCaptionHtml = newCaptionHtml[..990] + "...";
            payload["caption"] = newCaptionHtml;
            payload["parse_mode"] = "HTML";
        }

        using var doc = await CallAsync("copyMessage", payload, ct);
        if (doc is not null && doc.RootElement.TryGetProperty("ok", out var ok) && ok.GetBoolean())
            return doc.RootElement.GetProperty("result").GetProperty("message_id").GetInt64();
        return null;
    }

    public async Task<long?> SendMessageAsync(
        object chatId,
        string htmlText,
        object? replyMarkup = null,
        bool disableWebPagePreview = true,
        bool protectContent = false,
        CancellationToken ct = default)
    {
        if (htmlText.Length > 4000)
            htmlText = htmlText[..3980] + "...";

        var payload = new Dictionary<string, object?>
        {
            ["chat_id"] = chatId,
            ["text"] = htmlText,
            ["parse_mode"] = "HTML",
            ["disable_web_page_preview"] = disableWebPagePreview,
            ["protect_content"] = protectContent
        };
        if (replyMarkup is not null)
            payload["reply_markup"] = replyMarkup;

        using var doc = await CallAsync("sendMessage", payload, ct);
        if (doc is not null && doc.RootElement.TryGetProperty("ok", out var ok) && ok.GetBoolean())
            return doc.RootElement.GetProperty("result").GetProperty("message_id").GetInt64();
        return null;
    }

    public async Task<long?> SendPhotoAsync(
        object chatId,
        string photoOrUrl,
        string captionHtml,
        object? replyMarkup = null,
        WatermarkEngine? watermark = null,
        string? watermarkHandle = null,
        bool protectContent = false,
        CancellationToken ct = default)
    {
        if (captionHtml.Length > 1020)
            return await SendMessageAsync(chatId, captionHtml, replyMarkup, true, protectContent, ct);

        if (photoOrUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase))
        {
            var bytes = await DownloadMediaBytesAsync(photoOrUrl, maxBytes: 9 * 1024 * 1024, ct);
            if (bytes is not null)
            {
                if (watermark is not null && !string.IsNullOrWhiteSpace(watermarkHandle))
                    bytes = watermark.WatermarkPhoto(bytes, watermarkHandle);

                return await SendPhotoBytesAsync(chatId, bytes, captionHtml, replyMarkup, protectContent, ct);
            }
            return await SendMessageAsync(chatId, captionHtml, replyMarkup, true, protectContent, ct);
        }

        var payload = new Dictionary<string, object?>
        {
            ["chat_id"] = chatId,
            ["photo"] = photoOrUrl,
            ["caption"] = captionHtml,
            ["parse_mode"] = "HTML",
            ["protect_content"] = protectContent
        };
        if (replyMarkup is not null)
            payload["reply_markup"] = replyMarkup;

        using var doc2 = await CallAsync("sendPhoto", payload, ct);
        if (doc2 is not null && doc2.RootElement.TryGetProperty("ok", out var ok2) && ok2.GetBoolean())
            return doc2.RootElement.GetProperty("result").GetProperty("message_id").GetInt64();

        return await SendMessageAsync(chatId, captionHtml, replyMarkup, true, protectContent, ct);
    }

    public async Task<long?> SendPhotoBytesAsync(
        object chatId,
        byte[] photoBytes,
        string captionHtml,
        object? replyMarkup = null,
        bool protectContent = false,
        CancellationToken ct = default)
    {
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(chatId.ToString()!), "chat_id");
        form.Add(new StringContent(captionHtml, Encoding.UTF8), "caption");
        form.Add(new StringContent("HTML"), "parse_mode");
        if (protectContent)
            form.Add(new StringContent("true"), "protect_content");
        if (replyMarkup is not null)
            form.Add(new StringContent(JsonSerializer.Serialize(replyMarkup), Encoding.UTF8), "reply_markup");

        var fileContent = new ByteArrayContent(photoBytes);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        form.Add(fileContent, "photo", "photo.jpg");

        using var doc = await CallMultipartAsync("sendPhoto", form, ct);
        if (doc is not null && doc.RootElement.TryGetProperty("ok", out var ok) && ok.GetBoolean())
            return doc.RootElement.GetProperty("result").GetProperty("message_id").GetInt64();
        return null;
    }

    public async Task<long?> SendMediaGroupFromUrlsAsync(
        object chatId,
        List<string> photoUrls,
        string captionHtml,
        WatermarkEngine? watermark = null,
        string? watermarkHandle = null,
        bool protectContent = false,
        CancellationToken ct = default)
    {
        if (photoUrls.Count == 0)
            return await SendMessageAsync(chatId, captionHtml, protectContent: protectContent, ct: ct);

        if (photoUrls.Count == 1)
            return await SendPhotoAsync(chatId, photoUrls[0], captionHtml, watermark: watermark, watermarkHandle: watermarkHandle, protectContent: protectContent, ct: ct);

        if (captionHtml.Length > 1020)
            return await SendMessageAsync(chatId, captionHtml, protectContent: protectContent, ct: ct);

        var downloaded = new List<byte[]>();
        foreach (var url in photoUrls.Take(5))
        {
            var bytes = await DownloadMediaBytesAsync(url, maxBytes: 8 * 1024 * 1024, ct);
            if (bytes is not null)
            {
                if (watermark is not null && !string.IsNullOrWhiteSpace(watermarkHandle))
                    bytes = watermark.WatermarkPhoto(bytes, watermarkHandle);
                downloaded.Add(bytes);
            }
        }

        if (downloaded.Count == 0)
            return await SendMessageAsync(chatId, captionHtml, protectContent: protectContent, ct: ct);

        if (downloaded.Count == 1)
            return await SendPhotoBytesAsync(chatId, downloaded[0], captionHtml, protectContent: protectContent, ct: ct);

        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(chatId.ToString()!), "chat_id");
        if (protectContent)
            form.Add(new StringContent("true"), "protect_content");

        var mediaItems = new List<object>();
        for (int i = 0; i < downloaded.Count; i++)
        {
            var fieldName = $"photo{i}";
            var fc = new ByteArrayContent(downloaded[i]);
            fc.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
            form.Add(fc, fieldName, $"{fieldName}.jpg");

            if (i == 0)
            {
                mediaItems.Add(new
                {
                    type = "photo",
                    media = $"attach://{fieldName}",
                    caption = captionHtml,
                    parse_mode = "HTML"
                });
            }
            else
            {
                mediaItems.Add(new { type = "photo", media = $"attach://{fieldName}" });
            }
        }

        form.Add(new StringContent(JsonSerializer.Serialize(mediaItems), Encoding.UTF8), "media");
        using var doc = await CallMultipartAsync("sendMediaGroup", form, ct);
        if (doc is not null && doc.RootElement.TryGetProperty("ok", out var ok) && ok.GetBoolean())
        {
            var res = doc.RootElement.GetProperty("result");
            if (res.GetArrayLength() > 0)
                return res[0].GetProperty("message_id").GetInt64();
        }

        return await SendPhotoBytesAsync(chatId, downloaded[0], captionHtml, protectContent: protectContent, ct: ct);
    }

    public async Task<long?> SendVideoAsync(
        object chatId,
        string videoOrUrl,
        string captionHtml,
        object? replyMarkup = null,
        WatermarkEngine? watermark = null,
        string? watermarkHandle = null,
        bool protectContent = false,
        CancellationToken ct = default)
    {
        if (captionHtml.Length > 1020)
            captionHtml = captionHtml[..990] + "...";

        if (videoOrUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase))
        {
            var bytes = await DownloadMediaBytesAsync(videoOrUrl, maxBytes: 20 * 1024 * 1024, ct);
            if (bytes is not null)
            {
                ProcessedVideo pv = watermark is not null
                    ? await watermark.ProcessVideoWithWatermarkAsync(bytes, watermarkHandle ?? "chusttumani_uz", addWatermark: !string.IsNullOrWhiteSpace(watermarkHandle), ct)
                    : new ProcessedVideo { Bytes = bytes };

                return await SendVideoBytesAsync(chatId, pv.Bytes, captionHtml, replyMarkup, protectContent, pv.Width, pv.Height, pv.DurationSeconds, ct);
            }
            return null;
        }

        var payload = new Dictionary<string, object?>
        {
            ["chat_id"] = chatId,
            ["video"] = videoOrUrl,
            ["caption"] = captionHtml,
            ["parse_mode"] = "HTML",
            ["supports_streaming"] = true,
            ["protect_content"] = protectContent
        };
        if (replyMarkup is not null)
            payload["reply_markup"] = replyMarkup;

        using var doc2 = await CallAsync("sendVideo", payload, ct);
        if (doc2 is not null && doc2.RootElement.TryGetProperty("ok", out var ok2) && ok2.GetBoolean())
            return doc2.RootElement.GetProperty("result").GetProperty("message_id").GetInt64();
        return null;
    }

    public async Task<long?> SendVideoBytesAsync(
        object chatId,
        byte[] videoBytes,
        string captionHtml,
        object? replyMarkup = null,
        bool protectContent = false,
        int width = 0,
        int height = 0,
        int durationSec = 0,
        CancellationToken ct = default)
    {
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(chatId.ToString()!), "chat_id");
        form.Add(new StringContent(captionHtml, Encoding.UTF8), "caption");
        form.Add(new StringContent("HTML"), "parse_mode");
        form.Add(new StringContent("true"), "supports_streaming");
        if (width > 0) form.Add(new StringContent(width.ToString()), "width");
        if (height > 0) form.Add(new StringContent(height.ToString()), "height");
        if (durationSec > 0) form.Add(new StringContent(durationSec.ToString()), "duration");
        if (protectContent)
            form.Add(new StringContent("true"), "protect_content");
        if (replyMarkup is not null)
            form.Add(new StringContent(JsonSerializer.Serialize(replyMarkup), Encoding.UTF8), "reply_markup");

        var fc = new ByteArrayContent(videoBytes);
        fc.Headers.ContentType = new MediaTypeHeaderValue("video/mp4");
        form.Add(fc, "video", "video.mp4");

        using var doc = await CallMultipartAsync("sendVideo", form, ct);
        if (doc is not null && doc.RootElement.TryGetProperty("ok", out var ok) && ok.GetBoolean())
            return doc.RootElement.GetProperty("result").GetProperty("message_id").GetInt64();
        return null;
    }

    public async Task<long?> SendAnimationAsync(
        object chatId,
        string animOrUrl,
        string captionHtml,
        object? replyMarkup = null,
        WatermarkEngine? watermark = null,
        string? watermarkHandle = null,
        bool protectContent = false,
        CancellationToken ct = default)
    {
        if (captionHtml.Length > 1020)
            captionHtml = captionHtml[..990] + "...";

        if (animOrUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase) || File.Exists(animOrUrl))
        {
            var bytes = File.Exists(animOrUrl)
                ? await File.ReadAllBytesAsync(animOrUrl, ct)
                : await DownloadMediaBytesAsync(animOrUrl, maxBytes: 12 * 1024 * 1024, ct);
            if (bytes is not null)
            {
                bool shouldProcess = !File.Exists(animOrUrl) && watermark is not null;
                ProcessedVideo pv = shouldProcess
                    ? await watermark!.ProcessVideoWithWatermarkAsync(bytes, watermarkHandle ?? "chusttumani_uz", addWatermark: !string.IsNullOrWhiteSpace(watermarkHandle), ct)
                    : new ProcessedVideo { Bytes = bytes };

                using var form = new MultipartFormDataContent();
                form.Add(new StringContent(chatId.ToString()!), "chat_id");
                form.Add(new StringContent(captionHtml, Encoding.UTF8), "caption");
                form.Add(new StringContent("HTML"), "parse_mode");
                if (pv.Width > 0) form.Add(new StringContent(pv.Width.ToString()), "width");
                if (pv.Height > 0) form.Add(new StringContent(pv.Height.ToString()), "height");
                if (pv.DurationSeconds > 0) form.Add(new StringContent(pv.DurationSeconds.ToString()), "duration");
                if (protectContent)
                    form.Add(new StringContent("true"), "protect_content");
                if (replyMarkup is not null)
                    form.Add(new StringContent(JsonSerializer.Serialize(replyMarkup), Encoding.UTF8), "reply_markup");

                var fc = new ByteArrayContent(pv.Bytes);
                fc.Headers.ContentType = new MediaTypeHeaderValue("video/mp4");
                form.Add(fc, "animation", "animation.mp4");

                using var doc = await CallMultipartAsync("sendAnimation", form, ct);
                if (doc is not null && doc.RootElement.TryGetProperty("ok", out var ok) && ok.GetBoolean())
                    return doc.RootElement.GetProperty("result").GetProperty("message_id").GetInt64();
            }
            return null;
        }

        var payload = new Dictionary<string, object?>
        {
            ["chat_id"] = chatId,
            ["animation"] = animOrUrl,
            ["caption"] = captionHtml,
            ["parse_mode"] = "HTML",
            ["protect_content"] = protectContent
        };
        if (replyMarkup is not null)
            payload["reply_markup"] = replyMarkup;

        using var doc2 = await CallAsync("sendAnimation", payload, ct);
        if (doc2 is not null && doc2.RootElement.TryGetProperty("ok", out var ok2) && ok2.GetBoolean())
            return doc2.RootElement.GetProperty("result").GetProperty("message_id").GetInt64();
        return null;
    }

    public async Task<long?> SendAudioAsync(
        object chatId,
        string audioOrUrl,
        string captionHtml,
        object? replyMarkup = null,
        WatermarkEngine? watermark = null,
        string? watermarkHandle = null,
        bool protectContent = false,
        CancellationToken ct = default)
    {
        if (captionHtml.Length > 1020)
            captionHtml = captionHtml[..990] + "...";

        if (audioOrUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase))
        {
            var bytes = await DownloadMediaBytesAsync(audioOrUrl, maxBytes: 15 * 1024 * 1024, ct);
            if (bytes is not null)
            {
                if (watermark is not null && !string.IsNullOrWhiteSpace(watermarkHandle))
                    bytes = await watermark.TagAudioAsync(bytes, ".mp3", watermarkHandle, ct);

                using var form = new MultipartFormDataContent();
                form.Add(new StringContent(chatId.ToString()!), "chat_id");
                form.Add(new StringContent(captionHtml, Encoding.UTF8), "caption");
                form.Add(new StringContent("HTML"), "parse_mode");
                if (protectContent)
                    form.Add(new StringContent("true"), "protect_content");
                if (replyMarkup is not null)
                    form.Add(new StringContent(JsonSerializer.Serialize(replyMarkup), Encoding.UTF8), "reply_markup");
                var fc = new ByteArrayContent(bytes);
                fc.Headers.ContentType = new MediaTypeHeaderValue("audio/mpeg");
                form.Add(fc, "audio", "chusttumani_uz.mp3");

                using var doc = await CallMultipartAsync("sendAudio", form, ct);
                if (doc is not null && doc.RootElement.TryGetProperty("ok", out var ok) && ok.GetBoolean())
                    return doc.RootElement.GetProperty("result").GetProperty("message_id").GetInt64();
            }
            return null;
        }

        var payload = new Dictionary<string, object?>
        {
            ["chat_id"] = chatId,
            ["audio"] = audioOrUrl,
            ["caption"] = captionHtml,
            ["parse_mode"] = "HTML",
            ["protect_content"] = protectContent
        };
        if (replyMarkup is not null)
            payload["reply_markup"] = replyMarkup;
        using var doc2 = await CallAsync("sendAudio", payload, ct);
        if (doc2 is not null && doc2.RootElement.TryGetProperty("ok", out var ok2) && ok2.GetBoolean())
            return doc2.RootElement.GetProperty("result").GetProperty("message_id").GetInt64();
        return null;
    }

    public async Task<long?> SendVoiceAsync(
        object chatId,
        string voiceOrUrl,
        string captionHtml,
        object? replyMarkup = null,
        bool protectContent = false,
        CancellationToken ct = default)
    {
        if (captionHtml.Length > 1020)
            captionHtml = captionHtml[..990] + "...";

        if (voiceOrUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase))
        {
            var bytes = await DownloadMediaBytesAsync(voiceOrUrl, maxBytes: 12 * 1024 * 1024, ct);
            if (bytes is not null)
            {
                using var form = new MultipartFormDataContent();
                form.Add(new StringContent(chatId.ToString()!), "chat_id");
                form.Add(new StringContent(captionHtml, Encoding.UTF8), "caption");
                form.Add(new StringContent("HTML"), "parse_mode");
                if (protectContent)
                    form.Add(new StringContent("true"), "protect_content");
                if (replyMarkup is not null)
                    form.Add(new StringContent(JsonSerializer.Serialize(replyMarkup), Encoding.UTF8), "reply_markup");
                var fc = new ByteArrayContent(bytes);
                fc.Headers.ContentType = new MediaTypeHeaderValue("audio/ogg");
                form.Add(fc, "voice", "voice.ogg");

                using var doc = await CallMultipartAsync("sendVoice", form, ct);
                if (doc is not null && doc.RootElement.TryGetProperty("ok", out var ok) && ok.GetBoolean())
                    return doc.RootElement.GetProperty("result").GetProperty("message_id").GetInt64();
            }
            return null;
        }

        var payload = new Dictionary<string, object?>
        {
            ["chat_id"] = chatId,
            ["voice"] = voiceOrUrl,
            ["caption"] = captionHtml,
            ["parse_mode"] = "HTML",
            ["protect_content"] = protectContent
        };
        if (replyMarkup is not null)
            payload["reply_markup"] = replyMarkup;
        using var doc2 = await CallAsync("sendVoice", payload, ct);
        if (doc2 is not null && doc2.RootElement.TryGetProperty("ok", out var ok2) && ok2.GetBoolean())
            return doc2.RootElement.GetProperty("result").GetProperty("message_id").GetInt64();
        return null;
    }

    public async Task<long?> SendVideoNoteAsync(
        object chatId,
        string videoNoteFileId,
        object? replyMarkup = null,
        bool protectContent = false,
        CancellationToken ct = default)
    {
        var payload = new Dictionary<string, object?>
        {
            ["chat_id"] = chatId,
            ["video_note"] = videoNoteFileId,
            ["protect_content"] = protectContent
        };
        if (replyMarkup is not null)
            payload["reply_markup"] = replyMarkup;
        using var doc = await CallAsync("sendVideoNote", payload, ct);
        if (doc is not null && doc.RootElement.TryGetProperty("ok", out var ok) && ok.GetBoolean())
            return doc.RootElement.GetProperty("result").GetProperty("message_id").GetInt64();
        return null;
    }

    public async Task<long?> SendPollAsync(
        object chatId,
        CommunityPollDef poll,
        CancellationToken ct = default)
    {
        var payload = new Dictionary<string, object?>
        {
            ["chat_id"] = chatId,
            ["question"] = poll.Question,
            ["options"] = poll.Options.Select(o => new { text = o }).ToArray(),
            ["is_anonymous"] = true,
            ["type"] = poll.IsQuiz ? "quiz" : "regular"
        };

        if (poll.IsQuiz)
        {
            payload["correct_option_id"] = poll.CorrectOptionId;
            if (!string.IsNullOrWhiteSpace(poll.ExplanationHtml))
            {
                payload["explanation"] = poll.ExplanationHtml;
                payload["explanation_parse_mode"] = "HTML";
            }
        }
        else if (poll.AllowsMultipleAnswers)
        {
            payload["allows_multiple_answers"] = true;
        }

        using var doc = await CallAsync("sendPoll", payload, ct);
        if (doc is not null && doc.RootElement.TryGetProperty("ok", out var ok) && ok.GetBoolean())
            return doc.RootElement.GetProperty("result").GetProperty("message_id").GetInt64();
        return null;
    }

    public async Task<bool> DeleteMessageAsync(object chatId, long messageId, CancellationToken ct = default)
    {
        using var doc = await CallAsync("deleteMessage", new { chat_id = chatId, message_id = messageId }, ct);
        return doc is not null && doc.RootElement.TryGetProperty("ok", out var ok) && ok.GetBoolean();
    }

    public async Task<bool> RestrictChatMemberAsync(object chatId, long userId, int muteSeconds, CancellationToken ct = default)
    {
        long untilDate = DateTimeOffset.UtcNow.AddSeconds(muteSeconds).ToUnixTimeSeconds();
        using var doc = await CallAsync("restrictChatMember", new
        {
            chat_id = chatId,
            user_id = userId,
            until_date = untilDate,
            permissions = new
            {
                can_send_messages = false,
                can_send_audios = false,
                can_send_documents = false,
                can_send_photos = false,
                can_send_videos = false,
                can_send_video_notes = false,
                can_send_voice_notes = false,
                can_send_polls = false,
                can_send_other_messages = false,
                can_add_web_page_previews = false
            }
        }, ct);
        return doc is not null && doc.RootElement.TryGetProperty("ok", out var ok) && ok.GetBoolean();
    }

    public async Task<bool> BanChatMemberAsync(object chatId, long userId, CancellationToken ct = default)
    {
        using var doc = await CallAsync("banChatMember", new
        {
            chat_id = chatId,
            user_id = userId
        }, ct);
        return doc is not null && doc.RootElement.TryGetProperty("ok", out var ok) && ok.GetBoolean();
    }

    public async Task<bool> SetChatTitleAsync(object chatId, string title, CancellationToken ct = default)
    {
        using var doc = await CallAsync("setChatTitle", new { chat_id = chatId, title }, ct);
        return doc is not null && doc.RootElement.TryGetProperty("ok", out var ok) && ok.GetBoolean();
    }

    public async Task<bool> SetChatDescriptionAsync(object chatId, string description, CancellationToken ct = default)
    {
        using var doc = await CallAsync("setChatDescription", new { chat_id = chatId, description }, ct);
        return doc is not null && doc.RootElement.TryGetProperty("ok", out var ok) && ok.GetBoolean();
    }

    public async Task<bool> SetChatPhotoFromFileAsync(object chatId, string filePath, CancellationToken ct = default)
    {
        var bytes = await File.ReadAllBytesAsync(filePath, ct);
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(chatId.ToString()!), "chat_id");
        var fc = new ByteArrayContent(bytes);
        fc.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        form.Add(fc, "photo", Path.GetFileName(filePath));
        using var doc = await CallMultipartAsync("setChatPhoto", form, ct);
        return doc is not null && doc.RootElement.TryGetProperty("ok", out var ok) && ok.GetBoolean();
    }

    public Task<JsonDocument?> PinChatMessageAsync(object chatId, long messageId, bool disableNotification = true, CancellationToken ct = default)
        => CallAsync("pinChatMessage", new
        {
            chat_id = chatId,
            message_id = messageId,
            disable_notification = disableNotification
        }, ct);

    public Task<JsonDocument?> AnswerCallbackQueryAsync(string callbackQueryId, string text, CancellationToken ct = default)
        => CallAsync("answerCallbackQuery", new
        {
            callback_query_id = callbackQueryId,
            text
        }, ct);

    public Task<JsonDocument?> EditMessageReplyMarkupAsync(object chatId, long messageId, object? replyMarkup = null, CancellationToken ct = default)
        => CallAsync("editMessageReplyMarkup", new
        {
            chat_id = chatId,
            message_id = messageId,
            reply_markup = replyMarkup ?? new { inline_keyboard = Array.Empty<object>() }
        }, ct);

    public async Task<bool> IsChannelMemberAsync(object chatId, long userId, CancellationToken ct = default)
    {
        using var doc = await CallAsync("getChatMember", new { chat_id = chatId, user_id = userId }, ct);
        if (doc is null || !doc.RootElement.TryGetProperty("ok", out var ok) || !ok.GetBoolean())
            return false;
        var status = doc.RootElement.GetProperty("result").GetProperty("status").GetString();
        return status is "creator" or "administrator" or "member" or "restricted";
    }

    public Task<JsonDocument?> SetMyCommandsAsync(CancellationToken ct = default)
        => CallAsync("setMyCommands", new
        {
            commands = new[]
            {
                new { command = "start", description = "Бош меню (Мурожаат / Таклиф / Реклама)" },
                new { command = "invite", description = "Дўстларни таклиф қилиш ва рейтинг" },
                new { command = "murojaat", description = "Хабар ёки маҳалла муаммоси юбориш" },
                new { command = "topildi", description = "Йўқолди / Топилди эълони бериш" },
                new { command = "reklama", description = "Реклама буюртма бериш" },
                new { command = "obhavo", description = "Чуст ва Наманган об-ҳавоси & валюта" },
                new { command = "admin", description = "Админ бошқарув панели" }
            }
        }, ct);
}
