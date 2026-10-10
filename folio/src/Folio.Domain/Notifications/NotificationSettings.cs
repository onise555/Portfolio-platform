using System.Text.RegularExpressions;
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

    // SPEC 16.3: the week in one message, every Monday, in the channel the notices use.
    WeeklyDigest,

    // The account signed in from a browser it has not used before (or not for three months).
    // Last so that no stored kind changes its number.
    NewDeviceSignIn,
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

    /// <summary>
    /// When a notice that quiet hours alone are holding back may go: the end of the window, or
    /// null when nothing is holding it - it goes now, or it is below the urgency floor and does
    /// not go at all.
    ///
    /// <para>Quiet hours used to drop what they covered. "Do not disturb me at night" became
    /// "never tell me about the feedback that arrived at night", which is not what anybody who
    /// sets quiet hours means: the note should be waiting in the morning.</para>
    /// </summary>
    public TimeOnly? HeldUntil(Urgency urgency, TimeOnly localTime) =>
        urgency >= MinimumUrgency && urgency != Urgency.High && QuietHours is { } quiet && quiet.Covers(localTime)
            ? quiet.To
            : null;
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

    /// <summary>E.164: a plus sign and at most fifteen digits.</summary>
    public const int MaxPhoneNumberLength = 16;

    /// <summary>
    /// Enough for every browser one person uses and then some. A push subscription is a browser
    /// profile on a device, and a list that grows with every reinstall is a list of dead
    /// addresses the handler posts to on every notice.
    /// </summary>
    public const int MaxPushSubscriptions = 10;

    private static readonly Regex E164 = new(@"^\+[1-9][0-9]{1,14}$", RegexOptions.Compiled);

    private readonly List<NotificationPreference> _preferences = new();
    private readonly List<PushSubscription> _pushSubscriptions = new();

    private NotificationSettings(NotificationSettingsId id, PortfolioId portfolioId)
        : base(id) => PortfolioId = portfolioId;

    public PortfolioId PortfolioId { get; private set; }

    /// <summary>
    /// Where Telegram messages go. Null until the owner has connected the bot, which is why
    /// every send has to check rather than assume.
    /// </summary>
    public string? TelegramChatId { get; private set; }

    /// <summary>
    /// Where SMS goes, in E.164, or null until the owner gives one. The SMS sender had an
    /// address parameter and nothing anywhere that could fill it: the channel could be chosen
    /// on the settings page, was dropped with a warning on every notice, and no number of
    /// retries could have made it deliver.
    /// </summary>
    public string? PhoneNumber { get; private set; }

    public IReadOnlyList<NotificationPreference> Preferences => _preferences;

    /// <summary>Every browser that asked to be woken. Web push goes to all of them.</summary>
    public IReadOnlyList<PushSubscription> PushSubscriptions => _pushSubscriptions;

    /// <summary>
    /// The three parts above as one document, which is how the row stores them.
    ///
    /// <para>Private, and read and written only by persistence: the preferences have been one
    /// JSON column since the row existed, and the phone and the browsers joined that column
    /// rather than the table, so two addresses did not cost a migration. The getter composes,
    /// the setter decomposes, and the aggregate's own members stay the only way to change
    /// anything.</para>
    /// </summary>
    private NotificationDocument Stored
    {
        get => new(_preferences.ToList(), PhoneNumber, _pushSubscriptions.ToList());
        set
        {
            _preferences.Clear();
            _preferences.AddRange(value.Preferences);
            PhoneNumber = value.PhoneNumber;
            _pushSubscriptions.Clear();
            _pushSubscriptions.AddRange(value.PushSubscriptions);
        }
    }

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
    /// The number SMS goes to. Spaces, dashes, dots and brackets are the ways people write a
    /// number and are dropped; what is kept has to be E.164, because that is the only shape a
    /// gateway dials without guessing a country.
    /// </summary>
    public Result SetPhoneNumber(string? number)
    {
        var compact = new string((number ?? string.Empty)
            .Where(c => c is not (' ' or '-' or '.' or '(' or ')'))
            .ToArray());

        if (compact.Length > MaxPhoneNumberLength || !E164.IsMatch(compact))
            return Result.Fail(new Error("notification.phone",
                "A phone number is E.164: a plus sign, a country code and the digits, such as +995555123456."));

        PhoneNumber = compact;
        return Result.Ok();
    }

    public Result ClearPhoneNumber()
    {
        PhoneNumber = null;
        return Result.Ok();
    }

    /// <summary>
    /// A browser that asked to be woken. The same endpoint again is the same browser
    /// re-subscribing - a service worker does that after an update - so its keys are replaced
    /// and its id kept, rather than a second row that would be posted to twice.
    /// </summary>
    public Result<PushSubscriptionId> AddPushSubscription(
        string? endpoint, string? p256dh, string? auth, IDateTimeProvider clock)
    {
        var created = PushSubscription.Create(endpoint, p256dh, auth, clock.UtcNow);
        if (created.IsFailure) return Result<PushSubscriptionId>.Fail(created.Error);

        var existing = _pushSubscriptions.FindIndex(s =>
            string.Equals(s.Endpoint, created.Value.Endpoint, StringComparison.Ordinal));

        if (existing >= 0)
        {
            var kept = _pushSubscriptions[existing];
            _pushSubscriptions[existing] = created.Value with { Id = kept.Id, AddedAt = kept.AddedAt };
            return Result<PushSubscriptionId>.Ok(kept.Id);
        }

        if (_pushSubscriptions.Count >= MaxPushSubscriptions)
            return Result<PushSubscriptionId>.Fail(new Error("notification.push_limit",
                $"At most {MaxPushSubscriptions} browsers can be subscribed; remove one first."));

        _pushSubscriptions.Add(created.Value);
        return Result<PushSubscriptionId>.Ok(created.Value.Id);
    }

    public Result RemovePushSubscription(PushSubscriptionId id) =>
        _pushSubscriptions.RemoveAll(s => s.Id == id) == 0
            ? Result.Fail(new Error("notification.push_not_found", "There is no push subscription with that id."))
            : Result.Ok();

    /// <summary>
    /// The channels an event of this kind and urgency should reach right now, at the site's own
    /// local time. Empty when nothing is configured, when the urgency is below the floor, or
    /// when it is the middle of the owner's night and the event can wait.
    /// </summary>
    /// <summary>When the preference for this kind holds a notice back for quiet hours, until when.</summary>
    public TimeOnly? HeldUntil(NotificationKind kind, Urgency urgency, TimeOnly localTime) =>
        _preferences.FirstOrDefault(p => p.Kind == kind)?.HeldUntil(urgency, localTime);

    public IReadOnlyList<Channel> Route(NotificationKind kind, Urgency urgency, TimeOnly localTime)
    {
        var preference = _preferences.FirstOrDefault(p => p.Kind == kind);

        if (preference is null || !preference.ShouldDeliver(urgency, localTime))
            return Array.Empty<Channel>();

        // A channel with no address is dropped rather than attempted. Handing an unroutable
        // message to the outbox would retry it five times and park it, which reads in the log as
        // a broken integration rather than an unfinished setup. Telegram was always treated this
        // way; SMS and web push are now, for the same reason, instead of being skipped one layer
        // down with a warning about an address nothing could set.
        return preference.Channels
            .Where(c => c switch
            {
                Channel.Telegram => TelegramChatId is not null,
                Channel.Sms => PhoneNumber is not null,
                Channel.WebPush => _pushSubscriptions.Count > 0,
                _ => true,
            })
            .ToList();
    }
}
