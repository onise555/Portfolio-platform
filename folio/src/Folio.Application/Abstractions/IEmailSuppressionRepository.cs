using Folio.Domain.Notifications;

namespace Folio.Application.Abstractions;

public interface IEmailSuppressionRepository
{
    Task<EmailSuppression?> ByAddress(string address, CancellationToken ct);
    Task<IReadOnlyList<EmailSuppression>> List(CancellationToken ct);
    void Add(EmailSuppression suppression);
}
