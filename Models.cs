using System.Text.Json.Serialization;

namespace NamanganXalqiBot;

public sealed class BotConfig
{
    [JsonPropertyName("bot_token")]
    public string BotToken { get; set; } = "";

    [JsonPropertyName("channel_post_token")]
    public string ChannelPostToken { get; set; } = "";

    [JsonPropertyName("bot_username")]
    public string BotUsername { get; set; } = "";

    [JsonPropertyName("channel_chat_id")]
    public long ChannelChatId { get; set; } = 0;

    [JsonPropertyName("discussion_chat_id")]
    public long DiscussionChatId { get; set; } = -1005729261234;

    [JsonPropertyName("channel_username")]
    public string ChannelUsername { get; set; } = "";

    [JsonPropertyName("channel_title")]
    public string ChannelTitle { get; set; } = "Chust tumani";

    [JsonPropertyName("owner_chat_id")]
    public long OwnerChatId { get; set; } = 0;

    [JsonPropertyName("auto_post_official")]
    public bool AutoPostOfficial { get; set; } = true;

    [JsonPropertyName("auto_post_regional_news")]
    public bool AutoPostRegionalNews { get; set; } = true;

    [JsonPropertyName("poll_interval_minutes")]
    public int PollIntervalMinutes { get; set; } = 30;

    [JsonPropertyName("max_posts_per_cycle")]
    public int MaxPostsPerCycle { get; set; } = 1;

    [JsonPropertyName("max_bot_posts_per_day")]
    public int MaxBotPostsPerDay { get; set; } = 10;

    [JsonPropertyName("digest_hour_utc5")]
    public int DigestHourUtc5 { get; set; } = 7;

    [JsonPropertyName("digest_minute_utc5")]
    public int DigestMinuteUtc5 { get; set; } = 30;

    [JsonPropertyName("community_poll_hour_utc5")]
    public int CommunityPollHourUtc5 { get; set; } = 18;

    [JsonPropertyName("community_poll_minute_utc5")]
    public int CommunityPollMinuteUtc5 { get; set; } = 30;

    [JsonPropertyName("quiet_start_hour_utc5")]
    public int QuietStartHourUtc5 { get; set; } = 23;

    [JsonPropertyName("quiet_end_hour_utc5")]
    public int QuietEndHourUtc5 { get; set; } = 7;
}

public sealed class SourceDef
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("type")]
    public string Type { get; set; } = "telegram_web"; // telegram_web | rss

    [JsonPropertyName("username")]
    public string Username { get; set; } = "";

    [JsonPropertyName("url")]
    public string Url { get; set; } = "";

    [JsonPropertyName("label_uz")]
    public string LabelUz { get; set; } = "";

    [JsonPropertyName("category")]
    public string Category { get; set; } = "news"; // water | electricity | gas | fvb | khokimiyat | chust | news

    [JsonPropertyName("icon")]
    public string Icon { get; set; } = "📰";

    [JsonPropertyName("is_official")]
    public bool IsOfficial { get; set; } = true;

    [JsonPropertyName("skip_media_repost")]
    public bool SkipMediaRepost { get; set; } = false;

    [JsonPropertyName("watermark_media")]
    public bool WatermarkMedia { get; set; } = true;

    [JsonPropertyName("require_local_keyword")]
    public bool RequireLocalKeyword { get; set; } = false;

    [JsonPropertyName("priority")]
    public int Priority { get; set; } = 5;

    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; } = true;
}

public sealed class ScrapedPost
{
    public string UniqueKey { get; set; } = "";
    public string SourceId { get; set; } = "";
    public string SourceLabelUz { get; set; } = "";
    public string Category { get; set; } = "news";
    public string Icon { get; set; } = "📰";
    public bool IsOfficial { get; set; }
    public bool WatermarkMedia { get; set; }
    public bool IsUrgent { get; set; }
    public bool IsChustSpecific { get; set; }
    public bool IsRestoration { get; set; }
    public bool IsBudgetOrRepair { get; set; }
    public bool IsLightMemeOrVideo { get; set; }
    public bool IsDailyLifeImpact { get; set; }
    public bool IsGif { get; set; }
    public int Priority { get; set; }
    public string RawText { get; set; } = "";
    public string CleanText { get; set; } = "";
    public List<string> PhotoUrls { get; set; } = new();
    public string? VideoUrl { get; set; }
    public string? VoiceUrl { get; set; }
    public string? OriginalUrl { get; set; }
    public DateTimeOffset PublishedAtUtc { get; set; }
    public string ContentHash { get; set; } = "";
    public List<string> TopicTokens { get; set; } = new();

    public bool HasVideo => !string.IsNullOrWhiteSpace(VideoUrl);
    public bool HasVoice => !string.IsNullOrWhiteSpace(VoiceUrl);
    public bool HasPhotos => PhotoUrls.Count > 0;
}

public sealed class CommunityPollDef
{
    public string Question { get; set; } = "";
    public string[] Options { get; set; } = Array.Empty<string>();
    public bool IsQuiz { get; set; }
    public int CorrectOptionId { get; set; }
    public string? ExplanationHtml { get; set; }
    public bool AllowsMultipleAnswers { get; set; }
}

public sealed class PendingDraft
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("kind")]
    public string Kind { get; set; } = "news"; // news | murojaat | lost_found | reklama

    [JsonPropertyName("formatted_html")]
    public string FormattedHtml { get; set; } = "";

    [JsonPropertyName("photo_file_id")]
    public string? PhotoFileId { get; set; }

    [JsonPropertyName("video_file_id")]
    public string? VideoFileId { get; set; }

    [JsonPropertyName("animation_file_id")]
    public string? AnimationFileId { get; set; }

    [JsonPropertyName("audio_file_id")]
    public string? AudioFileId { get; set; }

    [JsonPropertyName("voice_file_id")]
    public string? VoiceFileId { get; set; }

    [JsonPropertyName("video_note_file_id")]
    public string? VideoNoteFileId { get; set; }

    [JsonPropertyName("voice_url")]
    public string? VoiceUrl { get; set; }

    [JsonPropertyName("is_gif")]
    public bool IsGif { get; set; } = false;

    [JsonPropertyName("local_gif_path")]
    public string? LocalGifPath { get; set; }

    [JsonPropertyName("sender_display_name")]
    public string SenderDisplayName { get; set; } = "";

    [JsonPropertyName("source_chat_id")]
    public long SourceChatId { get; set; } = 0;

    [JsonPropertyName("source_message_id")]
    public long SourceMessageId { get; set; } = 0;

    [JsonPropertyName("is_owner_forward")]
    public bool IsOwnerForward { get; set; } = false;

    [JsonPropertyName("photo_urls")]
    public List<string> PhotoUrls { get; set; } = new();

    [JsonPropertyName("video_url")]
    public string? VideoUrl { get; set; }

    [JsonPropertyName("sender_info")]
    public string SenderInfo { get; set; } = "";

    [JsonPropertyName("sender_user_id")]
    public long SenderUserId { get; set; } = 0;

    [JsonPropertyName("created_at_utc")]
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class UserDialogState
{
    [JsonPropertyName("mode")]
    public string Mode { get; set; } = ""; // murojaat | lost_found | reklama | admin_reply | admin_edit

    [JsonPropertyName("reply_target_user_id")]
    public long ReplyTargetUserId { get; set; } = 0;

    [JsonPropertyName("reply_target_label")]
    public string ReplyTargetLabel { get; set; } = "";

    [JsonPropertyName("edit_draft_id")]
    public string EditDraftId { get; set; } = "";

    [JsonPropertyName("reply_is_ad")]
    public bool ReplyIsAd { get; set; } = false;

    [JsonPropertyName("updated_at_utc")]
    public DateTimeOffset UpdatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class TopicFingerprint
{
    [JsonPropertyName("date_utc")]
    public DateTimeOffset DateUtc { get; set; } = DateTimeOffset.UtcNow;

    [JsonPropertyName("tokens")]
    public List<string> Tokens { get; set; } = new();
}

public sealed class BotState
{
    [JsonPropertyName("last_update_id")]
    public long LastUpdateId { get; set; } = 0;

    [JsonPropertyName("seen_keys")]
    public HashSet<string> SeenKeys { get; set; } = new();

    [JsonPropertyName("seen_hashes")]
    public HashSet<string> SeenHashes { get; set; } = new();

    [JsonPropertyName("pending_drafts")]
    public Dictionary<string, PendingDraft> PendingDrafts { get; set; } = new();

    [JsonPropertyName("user_dialogs")]
    public Dictionary<long, UserDialogState> UserDialogs { get; set; } = new();

    [JsonPropertyName("last_digest_date_utc5")]
    public string LastDigestDateUtc5 { get; set; } = "";

    [JsonPropertyName("last_poll_date_utc5")]
    public string LastPollDateUtc5 { get; set; } = "";

    [JsonPropertyName("next_poll_index")]
    public int NextPollIndex { get; set; } = 0;

    [JsonPropertyName("last_wisdom_date_utc5")]
    public string LastWisdomDateUtc5 { get; set; } = "";

    [JsonPropertyName("next_wisdom_index")]
    public int NextWisdomIndex { get; set; } = 0;

    [JsonPropertyName("total_published")]
    public int TotalPublished { get; set; } = 0;

    [JsonPropertyName("total_polls_sent")]
    public int TotalPollsSent { get; set; } = 0;

    [JsonPropertyName("total_citizen_submissions")]
    public int TotalCitizenSubmissions { get; set; } = 0;

    [JsonPropertyName("total_ad_inquiries")]
    public int TotalAdInquiries { get; set; } = 0;

    [JsonPropertyName("total_blocked_spam")]
    public int TotalBlockedSpam { get; set; } = 0;

    [JsonPropertyName("total_group_spam_deleted")]
    public int TotalGroupSpamDeleted { get; set; } = 0;

    [JsonPropertyName("banned_user_ids")]
    public HashSet<long> BannedUserIds { get; set; } = new();

    [JsonPropertyName("user_strikes")]
    public Dictionary<long, int> UserStrikes { get; set; } = new();

    [JsonPropertyName("group_strikes")]
    public Dictionary<long, int> GroupStrikes { get; set; } = new();

    [JsonPropertyName("pending_referrers")]
    public Dictionary<long, long> PendingReferrers { get; set; } = new();

    [JsonPropertyName("confirmed_referrals")]
    public Dictionary<long, long> ConfirmedReferrals { get; set; } = new();

    [JsonPropertyName("referral_counts")]
    public Dictionary<long, int> ReferralCounts { get; set; } = new();

    [JsonPropertyName("known_user_names")]
    public Dictionary<long, string> KnownUserNames { get; set; } = new();

    [JsonPropertyName("last_growth_post_date_utc5")]
    public string LastGrowthPostDateUtc5 { get; set; } = "";

    [JsonPropertyName("last_daily_summary_date_utc5")]
    public string LastDailySummaryDateUtc5 { get; set; } = "";

    [JsonPropertyName("today_date_utc5")]
    public string TodayDateUtc5 { get; set; } = "";

    [JsonPropertyName("today_published_count")]
    public int TodayPublishedCount { get; set; } = 0;

    [JsonPropertyName("today_bot_published_count")]
    public int TodayBotPublishedCount { get; set; } = 0;

    [JsonPropertyName("recent_topic_fingerprints")]
    public List<TopicFingerprint> RecentTopicFingerprints { get; set; } = new();

    [JsonPropertyName("today_group_spam_deleted")]
    public int TodayGroupSpamDeleted { get; set; } = 0;
}

public sealed class WeatherSummary
{
    public string CityUz { get; set; } = "";
    public double CurrentTemp { get; set; }
    public double MinTemp { get; set; }
    public double MaxTemp { get; set; }
    public double WindSpeed { get; set; }
    public int WeatherCode { get; set; }
}

public sealed class CurrencyRate
{
    public string Code { get; set; } = "";
    public string Rate { get; set; } = "";
    public string Diff { get; set; } = "";
    public string Date { get; set; } = "";
}
