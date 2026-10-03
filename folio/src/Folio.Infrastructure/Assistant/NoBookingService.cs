using Folio.Application.Abstractions;
using Folio.Domain.Common;

namespace Folio.Infrastructure.Assistant;

/// <summary>
/// The calendar that is not wired. ADR-25: an integration with no configuration disables
/// itself and says so with a stable code; the tool then offers the booking address on the
/// contact card instead. A Cal.com or Google Calendar client replaces this class and nothing
/// else when a key arrives.
/// </summary>
public sealed class NoBookingService : IBookingService
{
    public Task<Result<string>> Book(PortfolioId portfolioId, string? slot, string? name, string? email, CancellationToken ct) =>
        Task.FromResult(Result<string>.Fail(new Error("booking.unavailable",
            "No calendar is connected; use the booking address on the contact card.")));
}
