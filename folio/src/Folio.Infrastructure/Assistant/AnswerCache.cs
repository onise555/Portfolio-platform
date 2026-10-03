using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Folio.Application.Abstractions;
using Folio.Domain.Common;

namespace Folio.Infrastructure.Assistant;

/// <summary>
/// The same question asked twice costs one model call (SPEC §3.4: "a cache of identical
/// questions"). Keyed on the portfolio and the normalised question, held for an hour, bounded,
/// and holding only answers that cited something - an "I do not know" is cheap to say again
/// and may stop being true when the next piece is published.
/// </summary>
public sealed class AnswerCache
{
    private const int MaxEntries = 2_000;
    private static readonly TimeSpan Lifetime = TimeSpan.FromHours(1);
    private readonly ConcurrentDictionary<string, (AssistantReply Reply, DateTimeOffset At)> _entries = new();

    public bool TryGet(PortfolioId portfolioId, string question, DateTimeOffset now, out AssistantReply reply)
    {
        if (_entries.TryGetValue(Key(portfolioId, question), out var hit) && now - hit.At < Lifetime)
        {
            reply = hit.Reply;
            return true;
        }
        reply = null!;
        return false;
    }

    public void Put(PortfolioId portfolioId, string question, AssistantReply reply, DateTimeOffset now)
    {
        if (reply.Citations is not { Count: > 0 }) return;
        if (_entries.Count >= MaxEntries) _entries.Clear();
        _entries[Key(portfolioId, question)] = (reply, now);
    }

    private static string Key(PortfolioId portfolioId, string question)
    {
        var normalised = string.Join(' ', (question ?? string.Empty).ToLowerInvariant()
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        return portfolioId.Value.ToString("N") + ":" +
               Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalised)));
    }
}
