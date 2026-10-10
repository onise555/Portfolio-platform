using Folio.Application.Abstractions;
using Folio.Domain.Notifications;
using Folio.Domain.Users;
using Folio.Infrastructure.Outbox;
using Folio.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Folio.Infrastructure.Notifications;

/// <summary>
/// The new-device notice for an account that owns no portfolio - somebody who helps on one.
///
/// <para><see cref="NewDeviceSignInNotificationHandler"/> routes through a portfolio's preferences,
/// and a helper has no portfolio and so no preferences: without this, the one role most likely to
/// sign in from a borrowed computer would be the one never told. Written to the account's own
/// address, like the welcome and the reset, and not something a preference can switch off - for
/// the owner it is a switch because the owner has a settings page with the switch on it.</para>
///
/// <para>An account that owns a portfolio is left to the routed notice, so nobody hears twice.</para>
/// </summary>
public sealed class NewDeviceSignInEmailHandler : IOutboxMessageHandler
{
    private readonly FolioDbContext _db;
    private readonly IEnumerable<INotificationSender> _senders;
    private readonly ILogger<NewDeviceSignInEmailHandler> _logger;
    private readonly PublicOrigin _origin;

    public NewDeviceSignInEmailHandler(
        FolioDbContext db,
        IEnumerable<INotificationSender> senders,
        ILogger<NewDeviceSignInEmailHandler> logger,
        PublicOrigin? origin = null)
    {
        _db = db;
        _senders = senders;
        _logger = logger;
        _origin = origin ?? new PublicOrigin();
    }

    public string EventType => nameof(SignedInFromNewDevice);

    public async Task Handle(OutboxMessage message, CancellationToken ct)
    {
        var payload = JsonStore.Read<SignedInFromNewDevice>(message.Payload);

        if (await _db.Portfolios.AsNoTracking().AnyAsync(p => p.OwnerId == payload.UserId, ct)) return;

        var user = await _db.Users.AsNoTracking()
            .Where(u => u.Id == payload.UserId && u.Status != UserStatus.Deleted)
            .Select(u => new { Email = u.Email.Value })
            .FirstOrDefaultAsync(ct);

        if (user is null) return;

        var email = _senders.FirstOrDefault(s => s.Channel == Channel.Email);

        if (email is null)
        {
            _logger.LogError("No email sender is registered, so new-device notices cannot be sent to helpers.");
            return;
        }

        var (en, ka) = NewDeviceWords.Describe(payload);
        var account = $"{await _origin.Resolve(_db, null, ct)}/admin/account#sessions";

        var body =
            $"Your Folio account was signed in on {en}.\n\n"
            + "If that was you, there is nothing to do. If not, sign that session out and change your password.\n\n"
            + $"See where you are signed in: {account}\n\n"
            + "---\n\n"
            + $"თქვენს Folio-ს ანგარიშში შევიდნენ: {ka}.\n\n"
            + "თუ ეს თქვენ იყავით, არაფერია გასაკეთებელი. თუ არა, გამოიყვანეთ ეს სესია და შეცვალეთ პაროლი.\n\n"
            + $"ნახეთ, სად ხართ შესული: {account}";

        var sent = await email.Send(user.Email, "New sign-in to your Folio account", body, ct);

        // Thrown so the outbox retries: nothing secret rides in it, and a security notice that a
        // restarting mail server swallowed is the one kind that must not be lost.
        if (sent.IsFailure)
            throw new InvalidOperationException(
                $"The new-device notice for {payload.UserId.Value} was not sent: {sent.Error.Code} - {sent.Error.Message}");

        _logger.LogInformation("A new-device notice was emailed for {UserId}.", payload.UserId.Value);
    }
}
