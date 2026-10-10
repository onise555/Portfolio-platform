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
/// The link that proves an address: to the new one when the account is moving, to the current one
/// when the owner asked to confirm it.
///
/// <para>Shaped like <see cref="PasswordResetEmailHandler"/> and for its reasons. Addressed to the
/// account holder rather than routed through a portfolio's preferences, because nobody opts out of
/// being able to prove their own address. Delivered at most once and redacted from the outbox after,
/// because the payload is a working link: a second copy is a second way in, and a link that failed
/// to send is asked for again with one click.</para>
/// </summary>
public sealed class EmailConfirmationEmailHandler : IOutboxMessageHandler, IRedactAfterHandling
{
    private readonly FolioDbContext _db;
    private readonly IEnumerable<INotificationSender> _senders;
    private readonly IDateTimeProvider _clock;
    private readonly ILogger<EmailConfirmationEmailHandler> _logger;
    private readonly PublicOrigin _origin;

    public EmailConfirmationEmailHandler(
        FolioDbContext db,
        IEnumerable<INotificationSender> senders,
        IDateTimeProvider clock,
        ILogger<EmailConfirmationEmailHandler> logger,
        PublicOrigin? origin = null)
    {
        _db = db;
        _senders = senders;
        _clock = clock;
        _logger = logger;
        _origin = origin ?? new PublicOrigin();
    }

    public string EventType => nameof(EmailConfirmationRequested);

    public async Task Handle(OutboxMessage message, CancellationToken ct)
    {
        var payload = JsonStore.Read<EmailConfirmationRequested>(message.Payload);

        if (payload.ExpiresAt <= _clock.UtcNow)
        {
            _logger.LogWarning("An address confirmation for {UserId} expired before it could be sent.", payload.UserId.Value);
            return;
        }

        // Replaced by a later request, cancelled, or the account erased: only the link the account
        // is still waiting on is worth sending, and that one is identified by its digest.
        var waiting = await _db.Users.AsNoTracking().AnyAsync(u => u.Id == payload.UserId
            && u.Status == UserStatus.Active
            && u.EmailConfirmationDigest == PasswordResetToken.DigestOf(payload.Token), ct);

        if (!waiting)
        {
            _logger.LogInformation("The address confirmation for {UserId} is no longer waiting; it was not sent.", payload.UserId.Value);
            return;
        }

        var email = _senders.FirstOrDefault(s => s.Channel == Channel.Email);

        if (email is null)
        {
            _logger.LogError("No email sender is registered, so address confirmations cannot be sent.");
            return;
        }

        // The canonical host, else the configured front end - never the request's Host header, for
        // the reason the reset link never uses it: a link built from it can point anywhere.
        var origin = await _origin.Resolve(_db, null, ct);
        var link = $"{origin}/confirm-email?token={Uri.EscapeDataString(payload.Token)}";

        var hours = (int)Math.Max(1, Math.Round((payload.ExpiresAt - _clock.UtcNow).TotalHours));

        var (subject, en, ka) = payload.Moving
            ? ("Confirm your new address for Folio",
               "Somebody asked to move a Folio account to this address. Open this to confirm it is yours, "
               + "and the account will sign in with it from then on:",
               "ვიღაცამ მოითხოვა Folio-ს ანგარიშის ამ მისამართზე გადატანა. გახსენით, რომ დაადასტუროთ, "
               + "რომ ის თქვენია, და ანგარიში მას შემდეგ ამ მისამართით შევა:")
            : ("Confirm your address for Folio",
               "Open this to confirm that this address is yours and reaches you:",
               "გახსენით, რომ დაადასტუროთ, რომ ეს მისამართი თქვენია და წერილები გწვდებათ:");

        var body =
            $"{en}\n\n{link}\n\n"
            + $"The link works once and for about {hours} {(hours == 1 ? "hour" : "hours")}. "
            + "If you did not ask for this, ignore it and nothing changes.\n\n"
            + "---\n\n"
            + $"{ka}\n\n{link}\n\n"
            + $"ბმული ერთხელ მუშაობს, დაახლოებით {hours} საათის განმავლობაში. "
            + "თუ ეს თქვენ არ მოგითხოვიათ, უგულებელყავით და არაფერი შეიცვლება.";

        var sent = await email.Send(payload.Email, subject, body, ct);

        if (sent.IsFailure)
        {
            // Logged without the link: it is the one thing in this message that must not reach a log.
            _logger.LogError("The address confirmation for {UserId} was not sent: {Code}.", payload.UserId.Value, sent.Error.Code);
            return;
        }

        _logger.LogInformation("An address confirmation was sent for {UserId}.", payload.UserId.Value);
    }
}
