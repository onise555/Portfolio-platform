using System.Text;
using Folio.Application.Abstractions;
using Folio.Domain.Assistant;
using Folio.Domain.Common;

namespace Folio.Infrastructure.Assistant;

/// <summary>
/// Answers out of the portfolio's own search index, with citations, and says so when it finds
/// nothing.
///
/// <para>This is not a language model and does not pretend to be one. SPEC 3 asks for grounded
/// RAG - retrieval, then generation - and this is the retrieval half, shipped on its own because
/// the half that matters for correctness is which documents an answer is allowed to be about.
/// A model-backed responder swaps in behind <see cref="IAssistantResponder"/> and inherits every
/// rule in <see cref="Conversation"/> unchanged: who may speak, what is remembered, and what
/// stops for a confirmation.</para>
///
/// <para>The one behaviour worth having now is the one a model is worst at: when the index
/// returns nothing, this says nothing was found. A retrieval assistant that answers anyway is
/// the failure mode grounding exists to prevent.</para>
/// </summary>
public sealed class GroundedResponder : IAssistantResponder
{
    private const int MaxHits = 3;

    private readonly ISearchIndex _search;

    public GroundedResponder(ISearchIndex search) => _search = search;

    public async Task<Result<AssistantReply>> Respond(
        Conversation conversation, string message, CancellationToken ct)
    {
        var term = Term(message);

        if (term.Length == 0)
            return Result<AssistantReply>.Ok(new AssistantReply(
                "Ask me about a project, a technology, or a piece of the work and I will point you at it."));

        var hits = await _search.Search(
            conversation.PortfolioId, term, Folio.Application.Common.PageRequest.Of(1, MaxHits), ct);

        // Every word of the term has to match, and the noise list above is English - so a question
        // asked in Georgian keeps all of its words, including the ones that mean "what" and
        // "do you have", and requires the work to contain them too. Rather than write a stopword
        // list per language, which is a lexicon this system has no business owning, a term that
        // found nothing is tried again on its longest word: the one most likely to be a name, and
        // in "რა ნამუშევრები გაქვს Unity-ზე" that is what a reader was asking about anyway.
        if (hits.TotalCount == 0 && term.Contains(' ', StringComparison.Ordinal))
        {
            var longest = term
                .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .OrderByDescending(w => w.Length)
                .First();

            hits = await _search.Search(
                conversation.PortfolioId, longest,
                Folio.Application.Common.PageRequest.Of(1, MaxHits), ct);
        }

        if (hits.Items.Count == 0)
            return Result<AssistantReply>.Ok(new AssistantReply(
                $"Nothing in this portfolio matches \"{term}\". "
                + "I only answer from what is actually published here, so I would rather say that "
                + "than guess."));

        var answer = new StringBuilder();
        answer.Append(hits.Items.Count == 1
            ? "One thing here matches: "
            : $"{hits.Items.Count} things here match: ");

        answer.AppendJoin("; ", hits.Items.Select(h => $"{h.Title} ({h.Path})"));
        answer.Append('.');

        var top = hits.Items[0];
        if (!string.IsNullOrWhiteSpace(top.Snippet))
            answer.Append(' ').Append(top.Snippet.Trim());

        return Result<AssistantReply>.Ok(new AssistantReply(answer.ToString()));
    }

    /// <summary>
    /// The question reduced to something an index can match. Question words are dropped because
    /// "what" and "did" appear in every question and match nothing useful in any of them.
    ///
    /// <para>The list is English only, and deliberately: a stopword lexicon per language is a
    /// dictionary, and a portfolio has no business maintaining one. A question in any other
    /// language keeps all of its words and is caught by the retry in <c>Respond</c>.</para>
    /// </summary>
    private static string Term(string message)
    {
        string[] noise =
        [
            "what",
            "which",
            "who",
            "how",
            "why",
            "when",
            "where",
            "did",
            "do",
            "does",
            "you",
            "your",
            "the",
            "a",
            "an",
            "is",
            "are",
            "was",
            "were",
            "in",
            "on",
            "of",
            "and",
            "or",
            "for",
            "with",
            "about",
            "tell",
            "me",
            "show",
            "have",
            "has",
        ];

        var words = (message ?? string.Empty)
            .Split(new[] { ' ', '\t', '\n', '\r', ',', '.', '?', '!', ':', ';' },
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(w => w.Length > 1)
            .Where(w => !noise.Contains(w.ToLowerInvariant(), StringComparer.Ordinal))
            .ToList();

        // Everything was noise: fall back to the longest word rather than searching for nothing,
        // because "did you do Unity?" should still find Unity.
        if (words.Count == 0)
            return (message ?? string.Empty)
                .Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .OrderByDescending(w => w.Length)
                .FirstOrDefault()?.Trim('?', '.', '!', ',') ?? string.Empty;

        return string.Join(' ', words);
    }
}
