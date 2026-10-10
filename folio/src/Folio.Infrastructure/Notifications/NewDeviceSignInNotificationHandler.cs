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

        var (en, ka) = NewDeviceWords.Describe(payload);

        var body = ended
            ? new Text(
                $"Your account was signed in on {en}. That session has since been signed out.",
                $"თქვენს ანგარიშში შევიდნენ: {ka}. ეს სესია უკვე დახურულია.")
            : new Text(
                $"Your account was signed in on {en}. If that was you, there is nothing to do. "
                + "If not, sign that session out and change your password.",
                $"თქვენს ანგარიშში შევიდნენ: {ka}. თუ ეს თქვენ იყავით, არაფერია გასაკეთებელი. "
                + "თუ არა, გამოიყვანეთ ეს სესია და შეცვალეთ პაროლი.");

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
            new Text("New sign-in to your Folio", "ახალი შესვლა თქვენს Folio-ში"),
            body,
            actions,
            Open: "/admin/account#sessions",
            OpenLabel: new Text("See where you are signed in", "ნახეთ, სად ხართ შესული"));
    }
}

/// <summary>"iPhone · Safari, from Tbilisi, GE" in both languages, for the notice and the email alike.</summary>
internal static class NewDeviceWords
{
    public static (string En, string Ka) Describe(SignedInFromNewDevice e)
    {
        var device = string.IsNullOrWhiteSpace(e.Browser) ? e.Device : $"{e.Device} · {e.Browser}";

        var place = (e.City, e.Country) switch
        {
            ({ } city, { } country) => $"{city}, {country}",
            ({ } city, null) => city,
            (null, { } country) => country,
            _ => null,
        };

        return place is null
            ? (device, device)
            : ($"{device}, from {place}", $"{device}, {place}");
    }
}
