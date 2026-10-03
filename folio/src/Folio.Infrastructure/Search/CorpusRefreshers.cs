using Folio.Domain.Common;
using Folio.Domain.Work;
using Folio.Infrastructure.Outbox;
using Folio.Infrastructure.Persistence;
using Microsoft.Extensions.Logging;

namespace Folio.Infrastructure.Search;

/// <summary>
/// The corpus follows publication. Every event that changes what a visitor may find rebuilds
/// the portfolio's chunks; one handler per event type, because that is the outbox's shape.
/// Through the outbox rather than inside the publish command so that an embedding endpoint
/// being slow or down never delays or fails a publish (SPEC §9).
/// </summary>
public abstract class CorpusRefresher : IOutboxMessageHandler
{
    private readonly CorpusBuilder _builder;
    private readonly ILogger _logger;

    protected CorpusRefresher(CorpusBuilder builder, ILogger logger)
    {
        _builder = builder;
        _logger = logger;
    }

    public abstract string EventType { get; }

    protected abstract PortfolioId PortfolioOf(string payload);

    public async Task Handle(OutboxMessage message, CancellationToken ct)
    {
        var portfolioId = PortfolioOf(message.Payload);
        if (!await _builder.Rebuild(portfolioId, ct))
            _logger.LogInformation("Search corpus for {Portfolio} was not rebuilt; the next search will try again.", portfolioId);
    }
}

public sealed class PublishedCorpusRefresher : CorpusRefresher
{
    public PublishedCorpusRefresher(CorpusBuilder builder, ILogger<PublishedCorpusRefresher> logger)
        : base(builder, logger) { }

    public override string EventType => nameof(WorkItemPublished);

    protected override PortfolioId PortfolioOf(string payload) => JsonStore.Read<WorkItemPublished>(payload).PortfolioId;
}

public sealed class UnpublishedCorpusRefresher : CorpusRefresher
{
    public UnpublishedCorpusRefresher(CorpusBuilder builder, ILogger<UnpublishedCorpusRefresher> logger)
        : base(builder, logger) { }

    public override string EventType => nameof(WorkItemUnpublished);

    protected override PortfolioId PortfolioOf(string payload) => JsonStore.Read<WorkItemUnpublished>(payload).PortfolioId;
}

public sealed class ArchivedCorpusRefresher : CorpusRefresher
{
    public ArchivedCorpusRefresher(CorpusBuilder builder, ILogger<ArchivedCorpusRefresher> logger)
        : base(builder, logger) { }

    public override string EventType => nameof(WorkItemArchived);

    protected override PortfolioId PortfolioOf(string payload) => JsonStore.Read<WorkItemArchived>(payload).PortfolioId;
}

public sealed class DeletedCorpusRefresher : CorpusRefresher
{
    public DeletedCorpusRefresher(CorpusBuilder builder, ILogger<DeletedCorpusRefresher> logger)
        : base(builder, logger) { }

    public override string EventType => nameof(WorkItemDeleted);

    protected override PortfolioId PortfolioOf(string payload) => JsonStore.Read<WorkItemDeleted>(payload).PortfolioId;
}
