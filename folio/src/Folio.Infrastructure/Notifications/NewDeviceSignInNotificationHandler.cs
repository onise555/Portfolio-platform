using Folio.Application.Abstractions;
using Folio.Domain.Notifications;
using Folio.Domain.Users;
using Folio.Infrastructure.Outbox;
using Folio.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Folio.Infrastructure.Notifications;

/// <summary>
/// Tells the owner their account signed in from a browser it has not used before.
///
/// <para>The design sheet's notification switches end on "Sign-ins from a new device", and until
/// there were sessions on the server there was nothing to raise it: a cookie was the session, and
/// nothing could tell this laptop from a stranger's. Now each sign-in carries a device cookie, and
/// one the account has never presented is news.</para>
///
/// <para>High urgency, so quiet hours do not hold it. Either it is the owner signing in on a new
/// phone - awake, and the notice costs them a glance - or it is not, and then the morning is too
/// late. In Telegram the notice carries "Not me - sign it out", which ends exactly that session
/// from the phone, the way the feedback buttons moderate from it.</para>
///
/// <para>Routed through the portfolio the account owns. An account that owns none - a helper - is
/// written to directly by <see cref="NewDeviceSignInEmailHandler"/>, because a sign-in to an
/// account is the account holder's news whatever role they have.</para>
/// </summary>
public sealed class NewDeviceSignInNotificationHandler : NotificationHandler
{
    public NewDeviceSignInNotificationHandler(
        FolioDbContext db,
        IEnumerable<INotificationSender> senders,
        ILogger<NewDeviceSignInNotificationHandler> logger,
        PublicOrigin? origin = null)
        : base(db, senders, logger, origin) { }

    public override string EventType => nameof(SignedInFromNewDevice);

    public override NotificationKind Produces => NotificationKind.NewDeviceSignIn;

    /// <summary>The prefix of the Telegram button's data; the session id follows it.</summary>
    public const string EndSessionAction = "ss:end:";

    protected override async Task<Notice?> Read(OutboxMessage message, CancellationToken ct)
    {
        var payload = JsonStore.Read<SignedInFromNewDevice>(message.Payload);

        // An account that owns more than one portfolio is told once, through the one whose settings
        // say something about this kind; failing that, the published one, whose settings are the
        // ones the owner set up to be reached by.
        var owned = await Db.Portfolios.AsNoTracking()
            .Where(p => p.OwnerId == payload.UserId)
            .OrderBy(p => p.PublishedAt == null)
            .ThenBy(p => p.Slug)
            .Select(p => p.Id)
            .ToListAsync(ct);

        if (owned.Count == 0) return null;

        var portfolio = owned[0];

        foreach (var id in owned)
        {
            var settings = await Db.NotificationSettings.AsNoTracking()
                .FirstOrDefaultAsync(s => s.PortfolioId == id, ct);

            if (settings?.Preferences.Any(p => p.Kind == NotificationKind.NewDeviceSignIn) != true) continue;

            portfolio = id;
            break;
        }

        // Signed out between the sign-in and this message - from the account screen, or because
        // the owner already pressed the button on another channel. Still worth saying, and
        // nothing is left to press.
        var ended = await Db.SignInSessions.AsNoTracking()
            .Where(s => s.Id == payload.SessionId)
            .Select(s => s.EndedAt)
            .FirstOrDefaultAsync(ct) is not null;

        var (body, brief) = Words(payload, ended);

        var actions = ended
            ? null
            : new[]
            {
                new NoticeAction(new Text("Not me - sign it out", "მე არ ვარ - გამოიყვანე"),
                    $"{EndSessionAction}{payload.SessionId.Value:N}"),
            };

        return new Notice(
            portfolio,
            NotificationKind.NewDeviceSignIn,
            Urgency.High,
            new Text(NewDeviceWords.Subject.En, NewDeviceWords.Subject.Ka),
            body,
            actions,
            Open: "/admin/account#sessions",
            OpenLabel: new Text("See where you are signed in", "ნახეთ, სად ხართ შესული"),
            Brief: brief);
    }

    /// <summary>
    /// The notice, and its brief for a lock screen - where the remedy has to survive the cut, so it
    /// comes straight after the device. A session already over has nothing to remedy.
    /// </summary>
    private static (Text Body, Text? Brief) Words(SignedInFromNewDevice payload, bool ended)
    {
        var (en, ka) = NewDeviceWords.Describe(payload);

        if (ended)
            return (new Text(
                $"Your account was signed in on {en}. That session has since been signed out.",
                $"თქვენს ანგარიშში შევიდნენ: {ka}. ეს სესია უკვე დახურულია."), null);

        return (new Text(
                $"Your account was signed in on {en}. If that was you, there is nothing to do. "
                + "If not, sign that session out and change your password.",
                $"თქვენს ანგარიშში შევიდნენ: {ka}. თუ ეს თქვენ იყავით, არაფერია გასაკეთებელი. "
                + "თუ არა, გამოიყვანეთ ეს სესია და შეცვალეთ პაროლი."),
            new Text($"{Capital(en)}. Not you? Sign that session out and change your password.",
                $"{ka}. თქვენ არ ყოფილხართ? გამოიყვანეთ ეს სესია და შეცვალეთ პაროლი."));
    }

    private static string Capital(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];
}

/// <summary>"iPhone · Safari, from Tbilisi, GE" in both languages, for the notice and the email alike.</summary>
internal static class NewDeviceWords
{
    /// <summary>One subject for the owner's notice and a helper's email: both are about an account.</summary>
    public static readonly (string En, string Ka) Subject =
        ("New sign-in to your Folio account", "ახალი შესვლა თქვენს Folio-ს ანგარიშში");

    public static (string En, string Ka) Describe(SignedInFromNewDevice e)
    {
        var (deviceEn, deviceKa) = Device(e.Device);
        var browser = string.IsNullOrWhiteSpace(e.Browser) ? string.Empty : $" · {e.Browser}";

        var place = (e.City, e.Country) switch
        {
            ({ } city, { } country) => $"{city}, {country}",
            ({ } city, null) => city,
            (null, { } country) => country,
            _ => null,
        };

        return place is null
            ? (deviceEn + browser, deviceKa + browser)
            : ($"{deviceEn}{browser}, from {place}", $"{deviceKa}{browser}, {place}");
    }

    /// <summary>
    /// The account screen's device words, said in each language: "Android phone" is a name in
    /// English and two English words in a Georgian sentence, and "Unknown device" is a label that
    /// reads "signed in on Unknown device" in either.
    /// </summary>
    private static (string En, string Ka) Device(string? device) => device switch
    {
        null or "" or SignInDevice.UnknownDevice => ("an unknown device", "უცნობი მოწყობილობა"),
        "Android phone" => ("an Android phone", "Android-ტელეფონი"),
        "Android tablet" => ("an Android tablet", "Android-პლანშეტი"),
        "Windows PC" => ("a Windows PC", "Windows-კომპიუტერი"),
        "Linux PC" => ("a Linux PC", "Linux-კომპიუტერი"),
        "Mac" => ("a Mac", "Mac"),
        "Chromebook" => ("a Chromebook", "Chromebook"),
        "iPhone" => ("an iPhone", "iPhone"),
        "iPad" => ("an iPad", "iPad"),
        _ => (device, device),
    };
}
