namespace Folio.Application.Abstractions;

/// <summary>
/// Proposes alt text for an image the owner has just uploaded.
///
/// <para>ARCHITECTURE 14 lists this among the three pieces of intelligence worth having, and its
/// argument is the one that applies here rather than a general enthusiasm for models: the domain
/// already refuses an image without alt text — <c>media.alt_required</c> — so every upload stops
/// and waits for a sentence. A draft the owner corrects turns that stop into an edit.</para>
///
/// <para>A suggestion, never a value. The caller writes what comes back into a field the owner can
/// see and change before anything is stored, because a description nobody read is exactly the
/// alt text the invariant exists to prevent: present, and no use to the person it is for.</para>
/// </summary>
public interface IAltTextSuggester
{
    /// <summary>
    /// A one-sentence description, or null when there is nothing to offer — no model configured,
    /// an unreadable image, or a call that failed. Null is an ordinary answer and not an error:
    /// the owner types their own, which is what they did before this existed.
    /// </summary>
    Task<string?> Suggest(byte[] image, string contentType, CancellationToken ct);
}
