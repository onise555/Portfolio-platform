using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Folio.Application.Abstractions;
using Folio.Application.Contracts;

namespace Folio.Infrastructure.Visits;

/// <summary>
/// SPEC 4.3's live feed, as one channel per open dashboard.
///
/// <para>A singleton: the ingestion handler on one request and the stream endpoint on another
/// have to meet somewhere, and this is the whole of that somewhere. It holds nothing but the
/// open subscriptions - a pulse that nobody was listening for is dropped, which is right for a
/// feed whose only value is "now". There is no replay, and there is no second process: a
/// deployment with two instances shows each dashboard the batches its own instance ingested,
/// which is a known limit rather than a bug, and the one Redis would lift.</para>
///
/// <para>Bounded per subscriber with drop-oldest. A dashboard tab that stopped reading - a
/// laptop lid closed - must not hold an unbounded queue open on the server's behalf.</para>
/// </summary>
public sealed class VisitStream : IVisitStream
{
    private const int Backlog = 64;

    private readonly ConcurrentDictionary<Guid, (Guid PortfolioId, Channel<VisitPulse> Channel)> _subscribers = new();

    public int SubscriberCount => _subscribers.Count;

    public void Publish(VisitPulse pulse)
    {
        foreach (var subscriber in _subscribers.Values)
        {
            if (subscriber.PortfolioId == pulse.PortfolioId)
                subscriber.Channel.Writer.TryWrite(pulse);
        }
    }

    public async IAsyncEnumerable<VisitPulse> Subscribe(
        Guid portfolioId, [EnumeratorCancellation] CancellationToken ct)
    {
        var channel = Channel.CreateBounded<VisitPulse>(new BoundedChannelOptions(Backlog)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
            SingleWriter = false,
        });

        var key = Guid.NewGuid();
        _subscribers[key] = (portfolioId, channel);

        try
        {
            while (await channel.Reader.WaitToReadAsync(ct).ConfigureAwait(false))
            {
                while (channel.Reader.TryRead(out var pulse))
                    yield return pulse;
            }
        }
        finally
        {
            _subscribers.TryRemove(key, out _);
        }
    }
}
