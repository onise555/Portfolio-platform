using Folio.Application.Abstractions;
using Folio.Domain.Feedbacks;
using Folio.Domain.Notifications;
using Folio.Infrastructure.Outbox;
using Folio.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Folio.Infrastructure.Notifications;

/// <summary>
/// Delivers the owner's private answer to whoever left a note or a question.
///
/// <para>Signed with the portfolio's name, because that is who the visitor wrote to; the
/// address it comes from is the server's sender, which the visitor never chose. Plain text, in
/// the words the owner typed, and nothing added but a line saying what it answers - the original
/// is quoted, shortened, so a person who wrote to three portfolios knows which one is replying.</para>
///
/// <para>Thrown on failure so the outbox retries with backoff. An unconfigured sender is caught
/// before this is ever queued (<c>AnswerFeedbackHandler</c>); one configured since and broken
/// now is what the retries and the parked state are for.</para>
/// </summary>
public sealed partial class FeedbackAnswerEmailHandler : IOutboxMessageHandler
{
    private const int QuoteLength = 300;

    private readonly FolioDbContext _db;
    private readonly IEnumerable<INotificationSender> _senders;
    private readonly ILogger<FeedbackAnswerEmailHandler> _logger;

    public FeedbackAnswerEmailHandler(
        FolioDbContext db, IEnumerable<INotificationSender> senders, ILogger<FeedbackAnswerEmailHandler> logger)
    {
        _db = db;
        _senders = senders;
        _logger = logger;
    }

    public string EventType => nameof(FeedbackAnswered);

    [System.Text.RegularExpressions.GeneratedRegex(@"[Ⴀ-ჿ]", System.Text.RegularExpressions.RegexOptions.None, 1000)]
    private static partial System.Text.RegularExpressions.Regex Georgian();

    public async Task Handle(OutboxMessage message, CancellationToken ct)
    {
        var answered = JsonStore.Read<FeedbackAnswered>(message.Payload);

        var email = _senders.FirstOrDefault(s => s.Channel == Channel.Email);
        if (email is null)
        {
            _logger.LogError("No email sender is registered, so the answer to {FeedbackId} was not sent.",
                answered.FeedbackId.Value);
            return;
        }

        // The profile is one JSON column, so it is read whole and the name taken from it here.
        var profile = await _db.Portfolios.AsNoTracking()
            .Where(p => p.Id == answered.PortfolioId)
            .Select(p => p.Profile)
            .FirstOrDefaultAsync(ct);
        var signature = profile?.FullName ?? "Folio";

        // The original, shortened, read now: the answer must still go out if the note was erased
        // in the meantime, and then there is simply nothing to quote.
        var original = await _db.Feedbacks.AsNoTracking()
            .Where(f => f.Id == answered.FeedbackId)
            .Select(f => f.Body)
            .FirstOrDefaultAsync(ct);

        var quote = original is null
            ? string.Empty
            : "\n\n---\n"
              + (original.Value.Length > QuoteLength ? original.Value[..QuoteLength] + "…" : original.Value)
                  .Replace("\n", "\n> ", StringComparison.Ordinal)
                  .Insert(0, "> ");

        var body = $"{answered.AuthorName},\n\n{answered.Body}\n\n{signature}{quote}";

        // The conversation's language is the one the owner answered in: a note written and
        // answered in Georgian is not headed by an English line.
        var subject = Georgian().IsMatch(answered.Body) ? $"პასუხი: {signature}" : $"A reply from {signature}";

        var sent = await email.Send(answered.To, subject, body, ct);

        if (sent.IsFailure)
            throw new InvalidOperationException(
                $"The answer to feedback {answered.FeedbackId.Value} was not sent: "
                + $"{sent.Error.Code} - {sent.Error.Message}");
    }
}
