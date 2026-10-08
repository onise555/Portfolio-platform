using Folio.Domain.Common;

namespace Folio.Domain.Work;

/// <summary>
/// A piece's content blocks in another language - the case study itself, where
/// <see cref="Translation"/> covers only the title and summary a card shows.
///
/// <para>The same shape a page's translation has, and the same rules for the blocks a piece's
/// own list keeps: unique ids, orders contiguous from 0. Kept apart from <see cref="Translation"/>
/// rather than added to it, because the work list reads every piece's translations with each
/// card and must not start reading every case study in every language to draw a list.</para>
/// </summary>
public sealed record BlockTranslation(string Language, IReadOnlyList<ContentBlock> Blocks)
{
    public static Result<BlockTranslation> Create(string? language, IReadOnlyList<ContentBlock>? blocks)
    {
        var code = Translation.Normalise(language);
        if (!Translation.IsSupported(code))
            return Result<BlockTranslation>.Fail(new Error("translation.language",
                $"Supported languages are {string.Join(", ", Translation.Supported)}."));

        var content = blocks ?? Array.Empty<ContentBlock>();
        if (content.Count == 0)
            return Result<BlockTranslation>.Fail(new Error("translation.blocks_required",
                "A translated case study needs at least one block; to drop the translation, delete it."));

        if (content.Select(b => b.Id).Distinct().Count() != content.Count)
            return Result<BlockTranslation>.Fail(new Error("work.blocks_invalid", "Block ids must be unique."));

        var orders = content.Select(b => b.Order).OrderBy(o => o).ToList();
        for (var i = 0; i < orders.Count; i++)
        {
            if (orders[i] != i)
                return Result<BlockTranslation>.Fail(new Error("work.blocks_invalid",
                    "Block orders must be contiguous starting at 0."));
        }

        return Result<BlockTranslation>.Ok(new BlockTranslation(code, content.OrderBy(b => b.Order).ToList()));
    }
}
