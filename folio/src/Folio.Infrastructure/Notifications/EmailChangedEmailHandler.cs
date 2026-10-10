using Folio.Application.Abstractions;
using Folio.Domain.Notifications;
using Folio.Domain.Users;
using Folio.Infrastructure.Outbox;
using Folio.Infrastructure.Persistence;
using Microsoft.Extensions.Logging;

namespace Folio.Infrastructure.Notifications;

/// <summary>
/// Tells the old address that the account has moved away from it.
///
/// <para>If its owner moved it, this is a receipt. If they did not - somebody had the password and
/// a mailbox of their own - the old address is the one place left that still hears about the
/// account, and this is the warning. The new address is named with its mailbox shortened
/// ("n·····@example.com"): enough for the owner to recognise their own, not enough to hand a
/// stranger who reads the old mailbox somewhere new to look.</para>
///
/// <para>Retried like the welcome note when the mail server refuses: there is no secret in it, and
/// a warning that a restart swallowed is the kind that must not be lost.</para>
/// </summary>
public sealed class EmailChangedEmailHandler : IOutboxMessageHandler
{
    private readonly FolioDbContext _db;
    private readonly IEnumerable<INotificationSender> _senders;
    private readonly ILogger<EmailChangedEmailHandler> _logger;
    private readonly PublicOrigin _origin;

    public EmailChangedEmailHandler(
        FolioDbContext db,
        IEnumerable<INotificationSender> senders,
        ILogger<EmailChangedEmailHandler> logger,
        PublicOrigin? origin = null)
    {
        _db = db;
        _senders = senders;
        _logger = logger;
        _origin = origin ?? new PublicOrigin();
    }

    public string EventType => nameof(EmailChanged);

    public async Task Handle(OutboxMessage message, CancellationToken ct)
    {
        var payload = JsonStore.Read<EmailChanged>(message.Payload);

        var email = _senders.FirstOrDefault(s => s.Channel == Channel.Email);

        if (email is null)
        {
            _logger.LogError("No email sender is registered, so the old address cannot be told about a move.");
            return;
        }

        var shown = Shorten(payload.NewEmail);
        var reset = $"{await _origin.Resolve(_db, null, ct)}/admin/forgot";

        var body =
            $"The Folio account that used this address now signs in with {shown}.\n\n"
            + "If you made the change, there is nothing to do. If you did not, somebody else has your "
            + "password: reach the site's administrator, or ask for a reset while you still can.\n\n"
            + $"Ask for a new password: {reset}\n\n"
            + "---\n\n"
            + $"Folio-ს ანგარიში, რომელიც ამ მისამართს იყენებდა, ახლა {shown}-ით შედის.\n\n"
            + "თუ ეს თქვენ შეცვალეთ, არაფერია გასაკეთებელი. თუ არა, თქვენი პაროლი სხვასაც აქვს: "
            + "მიმართეთ საიტის ადმინისტრატორს, ან მოითხოვეთ ახალი პაროლი, სანამ შეგიძლიათ.\n\n"
            + $"ახალი პაროლის მოთხოვნა: {reset}";

        var sent = await email.Send(payload.OldEmail, "Your Folio account has a new address", body, ct);

        if (sent.IsFailure)
            throw new InvalidOperationException(
                $"The old address of {payload.UserId.Value} was not told about the move: {sent.Error.Code} - {sent.Error.Message}");

        _logger.LogInformation("The old address of {UserId} was told about the move.", payload.UserId.Value);
    }

    /// <summary>"nino.k@example.com" as "n·····@example.com": the first letter and the domain.</summary>
    internal static string Shorten(string address)
    {
        var at = address.IndexOf('@', StringComparison.Ordinal);
        return at <= 0 ? address : $"{address[0]}·····{address[at..]}";
    }
}
