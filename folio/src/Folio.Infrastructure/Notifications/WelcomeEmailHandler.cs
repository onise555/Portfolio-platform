using Folio.Application.Abstractions;
using Folio.Domain.Notifications;
using Folio.Domain.Users;
using Folio.Infrastructure.Outbox;
using Folio.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Folio.Infrastructure.Notifications;

/// <summary>
/// The welcome note, which closes the last gap in "every event is heard".
///
/// <para><c>UserRegistered</c> was raised from the first day and carried an allowance in
/// <c>ContainerRules</c> for as long: the means existed - the reset mail already went out through
/// the same sender - and the message did not. It is short on purpose. A new owner has one thing to
/// do next, and that is to sign in; everything else they will find on the other side of the
/// door.</para>
///
/// <para>Not a <see cref="NotificationHandler"/>, for the same reason the reset mail is not: it is
/// addressed to the account holder, not routed through a portfolio's preferences, and there is no
/// portfolio yet to have any. Unlike the reset mail it carries no secret, so it is at-least-once
/// like everything else - a welcome that arrives twice costs a shrug, and one that never arrives
/// because SMTP was restarting is the outbox's job to prevent.</para>
///
/// <para>Quiet when SMTP is absent (ADR-25): the sender answers success without connecting, and
/// the log says so once per message rather than parking anything.</para>
/// </summary>
public sealed class WelcomeEmailHandler : IOutboxMessageHandler
{
    private readonly FolioDbContext _db;
    private readonly IEnumerable<INotificationSender> _senders;
    private readonly ILogger<WelcomeEmailHandler> _logger;
    private readonly PublicOrigin _origin;

    public WelcomeEmailHandler(
        FolioDbContext db,
        IEnumerable<INotificationSender> senders,
        ILogger<WelcomeEmailHandler> logger,
        PublicOrigin? origin = null)
    {
        _db = db;
        _senders = senders;
        _logger = logger;
        _origin = origin ?? new PublicOrigin();
    }

    public string EventType => nameof(UserRegistered);

    public async Task Handle(OutboxMessage message, CancellationToken ct)
    {
        var payload = JsonStore.Read<UserRegistered>(message.Payload);

        // An erased account keeps its row with a placeholder address (deleted-...@deleted.invalid),
        // so "gone" is the status as well as a missing row: writing to the placeholder is a bounce
        // against the sender's reputation, and there is nobody there to welcome.
        var user = await _db.Users.AsNoTracking()
            .Where(u => u.Id == payload.UserId && u.Status != Domain.Users.UserStatus.Deleted)
            .Select(u => new { Email = u.Email.Value, u.DisplayName, u.Role })
            .FirstOrDefaultAsync(ct);

        // Registered and gone again before the message was delivered. At-least-once means a
        // handler meets a world that has moved on, and there is nobody left to welcome.
        if (user is null)
        {
            _logger.LogInformation(
                "User {UserId} no longer exists; no welcome email was sent.", payload.UserId.Value);
            return;
        }

        var email = _senders.FirstOrDefault(s => s.Channel == Channel.Email);

        if (email is null)
        {
            _logger.LogError("No email sender is registered, so welcome emails cannot be sent.");
            return;
        }

        // The canonical host, else the frontend's configured origin, for the same reason the reset
        // link uses them: a link to the wrong domain is a link that does not work. Relative only
        // when the instance knows neither.
        var admin = $"{await _origin.Resolve(_db, null, ct)}/admin";

        var body = Body(user.DisplayName, user.Role == UserRole.Collaborator, admin);

        var sent = await email.Send(user.Email, "Welcome to Folio", body, ct);

        // Thrown so the outbox retries: there is nothing secret in this message, and a mail server
        // that was restarting is exactly what the backoff exists for.
        if (sent.IsFailure)
            throw new InvalidOperationException(
                $"The welcome email to {user.DisplayName} ({user.Email}) was not sent: "
                + $"{sent.Error.Code} - {sent.Error.Message}");

        _logger.LogInformation("A welcome email was sent for {UserId}.", payload.UserId.Value);
    }

    /// <summary>
    /// The way in on its own "Label: address" line: plain text reads it as it is, and the HTML
    /// half draws it as a button. A helper owns no portfolio and is told what they will do
    /// instead: write drafts on the one they are added to (docs/ROLES.md).
    /// </summary>
    internal static string Body(string displayName, bool helper, string admin)
    {
        var name = Sentence(displayName);

        return $"Welcome to Folio, {name}\n\n"
            + (helper
                ? "Your account is ready. Sign in to help with the portfolio you are added to: "
                  + "you write and edit drafts, and its owner publishes them.\n\n"
                : "Your account is ready. Sign in to set up your portfolio: your profile, "
                  + "your work, and who gets told when somebody reads it.\n\n")
            + $"Open the admin: {admin}\n\n"
            + "---\n\n"
            + $"კეთილი იყოს თქვენი მობრძანება Folio-ში, {name}\n\n"
            + (helper
                ? "თქვენი ანგარიში მზადაა. შედით და დაეხმარეთ იმ პორტფოლიოზე მუშაობაში, რომელშიც დაგამატეს: "
                  + "თქვენ წერთ და ასწორებთ მონახაზებს, მისი მფლობელი კი მათ აქვეყნებს.\n\n"
                : "თქვენი ანგარიში მზადაა. შედით და მოაწყვეთ პორტფოლიო: პროფილი, "
                  + "ნამუშევრები და ვის ეცნობოს, როცა ვინმე მათ კითხულობს.\n\n")
            + $"ადმინის გახსნა: {admin}";
    }

    /// <summary>A name that closes a sentence: "Nino K." keeps its own full stop rather than gaining a second.</summary>
    private static string Sentence(string name) =>
        name.TrimEnd().EndsWith('.') ? name.TrimEnd() : name.TrimEnd() + ".";
}
