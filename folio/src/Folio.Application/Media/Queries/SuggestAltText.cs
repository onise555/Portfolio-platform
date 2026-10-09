using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Domain.Common;

namespace Folio.Application.Media;

/// <summary>
/// A proposed sentence for an image the owner is about to describe.
///
/// <para>A query and not a command, deliberately, and it is the distinction that matters: nothing
/// is written. The owner is shown a draft, edits it or replaces it, and the alt text that reaches
/// <c>MediaAsset</c> is the one they approved. A version of this that filled the field in would
/// satisfy <c>media.alt_required</c> and defeat it in the same stroke — the invariant is not there
/// to make the column non-null, it is there so somebody using a screen reader is told what the
/// picture shows.</para>
/// </summary>
public sealed record SuggestAltTextQuery(Guid ActorId, Guid MediaId) : IQuery<AltTextSuggestion>;

/// <summary>Null when there is nothing to offer, which is an ordinary answer.</summary>
public sealed record AltTextSuggestion(string? Text);

public sealed class SuggestAltTextHandler : IQueryHandler<SuggestAltTextQuery, AltTextSuggestion>
{
    private readonly IMediaAssetRepository _media;
    private readonly IMediaStorage _storage;
    private readonly IAltTextSuggester _suggester;

    private readonly IPortfolioRepository? _portfolios;

    public SuggestAltTextHandler(
        IMediaAssetRepository media, IMediaStorage storage, IAltTextSuggester suggester, IPortfolioRepository? portfolios = null)
    {
        _portfolios = portfolios;
        _media = media;
        _storage = storage;
        _suggester = suggester;
    }

    public async Task<Result<AltTextSuggestion>> Handle(SuggestAltTextQuery q, CancellationToken ct)
    {
        // The owner's file, or the owner's library for someone who helps (docs/ROLES.md).
        var loaded = await MediaAccess.ForEditor(_media, _portfolios, q.MediaId, q.ActorId, ct);
        if (loaded.IsFailure) return Result<AltTextSuggestion>.Fail(loaded.Error);
        var asset = loaded.Value;

        var content = await _storage.Open(asset.StorageKey, ct);
        if (content is null) return Result<AltTextSuggestion>.Ok(new AltTextSuggestion(null));

        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, ct);

        var suggestion = await _suggester.Suggest(
            buffer.ToArray(), asset.ContentType ?? string.Empty, ct);

        return Result<AltTextSuggestion>.Ok(new AltTextSuggestion(suggestion));
    }
}
