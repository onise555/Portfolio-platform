using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.Domain.Portfolios;
using Folio.Infrastructure.Persistence;

namespace Folio.Infrastructure.Content;

public sealed class PortfolioContentRestorer : IPortfolioContentRestorer
{
    private readonly IDateTimeProvider _clock;

    public PortfolioContentRestorer(IDateTimeProvider clock) => _clock = clock;

    public Result Restore(Portfolio portfolio, string payload)
    {
        PortfolioContent content;

        try
        {
            content = JsonStore.Read<PortfolioContent>(payload);
        }
        catch (Exception e) when (e is InvalidOperationException or System.Text.Json.JsonException)
        {
            return Result.Fail(new Error("snapshot.unreadable",
                "This revision can no longer be restored: it does not satisfy the rules the model has now."));
        }

        return content.RestoreOnto(portfolio, _clock);
    }
}
