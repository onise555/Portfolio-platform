using Folio.Domain.Common;

namespace Folio.Application.Abstractions;

/// <summary>
/// A calendar behind the book_call tool (SPEC §3.3 names Cal.com or Google Calendar). Absent
/// configuration means the service answers <c>booking.unavailable</c> and the tool falls back
/// to the booking address on the portfolio's contact card, which is what a visitor had before.
/// </summary>
public interface IBookingService
{
    Task<Result<string>> Book(PortfolioId portfolioId, string? slot, string? name, string? email, CancellationToken ct);
}
