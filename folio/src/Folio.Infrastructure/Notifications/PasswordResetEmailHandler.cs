using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.Domain.Notifications;
using Folio.Domain.Users;
using Folio.Infrastructure.Outbox;
using Folio.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Folio.Infrastructure.Notifications;

/// <summary>
/// Sends the one email without which "forgot password" is a button that does nothing.
///
/// <para>Everything else existed. <c>User.BeginPasswordReset</c> minted a token, stored its digest
/// and raised <c>PasswordResetRequested</c> carrying the plaintext; <c>/auth/forgot-password</c>
/// answered 204; <c>/auth/reset-password</c> would redeem the token. Nothing subscribed to the
/// event, so the token was written to the outbox and dispatched to nobody, and the person who
/// clicked the button waited for an email that was never going to arrive. The handler's own
/// doc comment said "until the email handler exists (stage 3)". This is stage 3.</para>
///
/// <para>Not a <see cref="NotificationHandler"/>, deliberately. That base routes through the
/// portfolio's notification preferences, and a password reset is not a notification: it is
/// addressed to the account holder rather than the portfolio owner, and nobody opts out of being
/// able to get back into their own account.</para>
///
/// <para><b>Delivered at most once, on purpose.</b> The outbox is at-least-once everywhere else,
/// which is right when redelivery is harmless. Here the payload is a bearer credential: a second
/// attempt means a second copy of a working reset link, and a message that cannot be delivered
/// must not sit in a table holding one. So this message is redacted the moment it reaches a
/// terminal state, and a reset that fails to send is simply requested again - which costs the
/// person one click and costs an attacker a token that no longer exists anywhere.</para>
/// </summary>
public sealed class PasswordResetEmailHandler : IOutboxMessageHandler, IRedactAfterHandling
{
    private readonly FolioDbContext _db;
    private readonly IEnumerable<INotificationSender> _senders;
    private readonly IDateTimeProvider _clock;
    private readonly ILogger<PasswordResetEmailHandler> _logger;

    public PasswordResetEmailHandler(
        FolioDbContext db,
        IEnumerable<INotificationSender> senders,
        IDateTimeProvider clock,
        ILogger<PasswordResetEmailHandler> logger)
    {
        _db = db;
        _senders = senders;
        _clock = clock;
        _logger = logger;
    }

    public string EventType => nameof(PasswordResetRequested);

    public async Task Handle(OutboxMessage message, CancellationToken ct)
    {
        var payload = JsonStore.Read<PasswordResetRequested>(message.Payload);

        // A message that outlived its own token. At-least-once delivery means a handler can run
        // an hour late, and a link that no longer works is worse than no email: it teaches the
        // person that resets are broken.
        if (payload.ExpiresAt <= _clock.UtcNow)
        {
            _logger.LogWarning(
                "A password reset for {UserId} expired at {ExpiresAt} before it could be sent.",
                payload.UserId.Value, payload.ExpiresAt);
            return;
        }

        var email = _senders.FirstOrDefault(s => s.Channel == Channel.Email);

        if (email is null)
        {
            _logger.LogError("No email sender is registered, so password resets cannot be sent.");
            return;
        }

        var host = await _db.SiteSettings.AsNoTracking()
            .Select(s => s.CanonicalHost)
            .FirstOrDefaultAsync(ct);

        // The address the person will actually be at. Falling back to a relative path rather than
        // guessing a host: a reset link pointing at the wrong domain is a link that cannot work,
        // and one pointing at an attacker-supplied host is worse than one that is merely awkward.
        var link = string.IsNullOrWhiteSpace(host)
            ? $"/reset-password?token={Uri.EscapeDataString(payload.Token)}"
            : $"https://{host.Trim().TrimEnd('/')}/reset-password?token={Uri.EscapeDataString(payload.Token)}";

        var minutes = (int)Math.Max(1, Math.Round((payload.ExpiresAt - _clock.UtcNow).TotalMinutes));

        var body =
            $"Somebody asked to reset the password for this account.\n\n{link}\n\n"
            + $"The link works once and expires in about {minutes} minute(s). "
            + "If this was not you, nothing has changed and you can ignore this message.\n\n"
            + "---\n\n"
            + $"ვიღაცამ მოითხოვა ამ ანგარიშის პაროლის აღდგენა.\n\n{link}\n\n"
            + $"ბმული ერთხელ მუშაობს და იწურება დაახლოებით {minutes} წუთში. "
            + "თუ ეს თქვენ არ ყოფილხართ, არაფერი შეცვლილა და შეგიძლიათ უგულებელყოთ.";

        var sent = await email.Send(payload.Email, "Reset your Folio password", body, ct);

        if (sent.IsFailure)
        {
            // Logged without the token or the body. Everything else here can go in a log; the one
            // thing that must not is the credential this message exists to carry.
            _logger.LogError(
                "The password reset email for {UserId} was not sent: {Code}.",
                payload.UserId.Value, sent.Error.Code);
            return;
        }

        _logger.LogInformation("A password reset email was sent for {UserId}.", payload.UserId.Value);
    }
}
