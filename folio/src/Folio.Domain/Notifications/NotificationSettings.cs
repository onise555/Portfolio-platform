using Folio.Domain.Common;

namespace Folio.Domain.Notifications;

/// <summary>What happened. The list SPEC 5 names, unchanged.</summary>
public enum NotificationKind
{
    NewFeedback,
    HighIntentVisitor,
    ShareLinkOpened,
    CvRequested,
    ChatHandoff,
    BuildFailed,
    LinkRotted,
}

/// <summary>
/// Where it goes. Telegram before SMS deliberately: SPEC 5 chooses it because it is free,
/// instant, and can carry the approve/reject buttons that make moderation possible from a phone.
/// SMS stays as a fallback behind the same interface.
/// </summary>
public enum Channel { Telegram, Email, Sms, WebPush }

public enum Urgency { Low, Normal, High }

/// <summary>
/// A window in which routine notifications wait.
///
/// <para>Stored as local wall-clock times against the site's own time zone rather than as UTC
/// instants: "do not wake me between 23:00 and 08:00" is a statement about the owner's night,
/// and a UTC window would drift across it twice a year.</para>
/// </summary>
public sealed record QuietHours(TimeOnly From, TimeOnly To)
{
    /// <summary>
    /// Whether <paramref name="localTime"/> falls inside the window, handling the ordinary case
    /// where it wraps past midnight - which is the only shape anybody actually configures.
    /// </summary>
    public bool Covers(TimeOnly localTime) =>
        From <= To
            ? localTime >= From && localTime < To
            : localTime >= From || localTime < To;

    public static Result<QuietHours> Create(TimeOnly from, TimeOnly to) =>
        from == to
            ? Result<QuietHours>.Fail(new Error("notification.quiet_hours",
                "Quiet hours that start and end at the same moment cover either nothing or everything."))
            : Result<QuietHours>.Ok(new QuietHours(from, to));
}

/// <summary>
/// One rule: what to be told about, where, how urgent it has to be, and when not to be disturbed.
/// </summary>
public sealed record NotificationPreference(
    NotificationKind Kind,
    IReadOnlyList<Channel> Channels,
    QuietHours? QuietHours,
    Urgency MinimumUrgency)
{
    public static Result<NotificationPreference> Create(
        NotificationKind kind, IReadOnlyList<Channel> channels,
        QuietHours? quietHours, Urgency minimumUrgency)
    {
        if (channels.Count == 0)
            return Result<NotificationPreference>.Fail(new Error("notification.channels",
                "A preference names at least one channel, or it is not a preference."));

        if (channels.Distinct().Count() != channels.Count)
            return Result<NotificationPreference>.Fail(new Error("notification.channels_duplicate",
                "Each channel appears once."));

        return Result<NotificationPreference>.Ok(
            new NotificationPreference(kind, channels.ToList(), quietHours, minimumUrgency));
    }

    /// <summary>
    /// Whether an event of this urgency, arriving at this local time, should be delivered now.
    ///
    /// <para>High urgency ignores quiet hours. That is the point of having a level: a build that
    /// broke the site at two in the morning is exactly the thing worth being woken for, and a
    /// quiet-hours rule that silenced it would make the whole mechanism untrustworthy.</para>
    /// </summary>
    public bool ShouldDeliver(Urgency urgency, TimeOnly localTime) =>
        urgency >= MinimumUrgency
        && (urgency == Urgency.High || QuietHours is null || !QuietHours.Covers(localTime));
}

/// <summary>
/// The owner's notification rules for one portfolio.
///
/// <para>Its own aggregate rather than a field on <c>Portfolio</c>, because it is edited at a
/// different moment, by a different concern, and changes far more often than a portfolio does.</para>
/// </summary>
public sealed class NotificationSettings : AggregateRoot<NotificationSettingsId>
{
#pragma warning disable CS8618 // EF Core materialization
    private NotificationSettings() { }
#pragma warning restore CS8618

    public const int MaxTelegramChatIdLength = 40;

    private readonly List<NotificationPreference> _preferences = new();

    private NotificationSettings(NotificationSettingsId id, PortfolioId portfolioId)
        : base(id) => PortfolioId = portfolioId;

    public PortfolioId PortfolioId { get; private set; }

    /// <summary>
    /// Where Telegram messages go. Null until the owner has connected the bot, which is why
    /// every send has to check rather than assume.
    /// </summary>
    public string? TelegramChatId { get; private set; }

    public IReadOnlyList<NotificationPreference> Preferences => _preferences;

    public static Result<NotificationSettings> Create(PortfolioId portfolioId) =>
        Result<NotificationSettings>.Ok(new NotificationSettings(NotificationSettingsId.New(), portfolioId));

    /// <summary>Upsert by kind: one rule per kind, or two rules could disagree about the same event.</summary>
    public Result Set(NotificationPreference preference)
    {
        _preferences.RemoveAll(p => p.Kind == preference.Kind);
        _preferences.Add(preference);
        return Result.Ok();
    }

    public Result Remove(NotificationKind kind) =>
        _preferences.RemoveAll(p => p.Kind == kind) == 0
            ? Result.Fail(new Error("notification.not_configured", "There is no preference for that kind."))
            : Result.Ok();

    public Result ConnectTelegram(string? chatId)
    {
        if (string.IsNullOrWhiteSpace(chatId))
            return Result.Fail(new Error("notification.telegram_chat", "A Telegram chat id is required."));

        if (chatId.Trim().Length > MaxTelegramChatIdLength)
            return Result.Fail(new Error("notification.telegram_chat",
                $"A Telegram chat id is at most {MaxTelegramChatIdLength} characters."));

        TelegramChatId = chatId.Trim();
        return Result.Ok();
    }

    public Result DisconnectTelegram()
    {
        TelegramChatId = null;

        // Not an error to disconnect twice: the caller wanted it disconnected, and it is.
        return Result.Ok();
    }

    /// <summary>
    /// The channels an event of this kind and urgency should reach right now, at the site's own
    /// local time. Empty when nothing is configured, when the urgency is below the floor, or
    /// when it is the middle of the owner's night and the event can wait.
    /// </summary>
    public IReadOnlyList<Channel> Route(NotificationKind kind, Urgency urgency, TimeOnly localTime)
    {
        var preference = _preferences.FirstOrDefault(p => p.Kind == kind);

        if (preference is null || !preference.ShouldDeliver(urgency, localTime))
            return Array.Empty<Channel>();

        // Telegram is dropped rather than attempted when the bot was never connected. Handing an
        // unroutable message to the outbox would retry it five times and park it, which reads in
        // the log as a broken integration rather than an unfinished setup.
        return preference.Channels
            .Where(c => c != Channel.Telegram || TelegramChatId is not null)
            .ToList();
    }
}
