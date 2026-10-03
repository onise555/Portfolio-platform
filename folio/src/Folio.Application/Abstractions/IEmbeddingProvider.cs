namespace Folio.Application.Abstractions;

/// <summary>
/// Turns text into vectors, so that "movie" can find a short film (SPEC §3.1, §18).
///
/// <para>ADR-25: an unconfigured deployment has a provider that says it is not available, and
/// search is the SQL scan it always was. Nothing else in the system asks whether embeddings
/// exist; it asks this.</para>
/// </summary>
public interface IEmbeddingProvider
{
    bool IsAvailable { get; }

    /// <summary>
    /// One vector per text, in order, or an empty list when the provider could not answer (the
    /// endpoint is down, the day's budget is spent). An empty answer is never an exception: the
    /// caller falls back to the exact match, which is SPEC §9's rule for every AI dependency.
    /// </summary>
    Task<IReadOnlyList<float[]>> Embed(IReadOnlyList<string> texts, CancellationToken ct);
}
