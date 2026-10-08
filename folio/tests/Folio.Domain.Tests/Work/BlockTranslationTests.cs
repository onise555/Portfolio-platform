using Folio.Domain.Common;
using Folio.Domain.Work;
using Folio.TestKit;

namespace Folio.Domain.Tests;

/// <summary>
/// Captions on every block that shows something, and the case study in another language - kept
/// with the title it is read under, and removed with it.
/// </summary>
public static class BlockTranslationTests
{
    public static void Run()
    {
        Check.Section("Blocks / a caption under code, a diagram, an embed and a comparison");

        var longCaption = new string('c', 301);
        Check.Fails(CodeBlock.Create(0, "csharp", "var x = 1;", caption: longCaption), "block.caption_long",
            "a code block's caption is held to the media block's limit");
        Check.Fails(DiagramBlock.Create(0, "graph TD; A-->B", false, caption: longCaption), "block.caption_long",
            "and so is a diagram's");
        Check.Fails(EmbedBlock.Create(0, WebUrl.Create("https://example.com/talk").Value, EmbedProvider.Other, caption: longCaption),
            "block.caption_long", "and an embed's");
        Check.Fails(ComparisonBlock.Create(0, MediaId.New(), MediaId.New(), ComparisonMode.Slider, caption: longCaption),
            "block.caption_long", "and a comparison's");

        Check.True(CodeBlock.Create(0, "csharp", "var x = 1;", caption: "  The retry loop.  ").Value.Caption == "The retry loop.",
            "a caption is kept, trimmed");
        Check.True(DiagramBlock.Create(0, "graph TD; A-->B", false, caption: "   ").Value.Caption is null,
            "and a blank one is no caption at all");
        Check.True(EmbedBlock.Create(0, WebUrl.Create("https://example.com/talk").Value, EmbedProvider.Other, caption: "The talk").Value.Caption == "The talk"
                   && ComparisonBlock.Create(0, MediaId.New(), MediaId.New(), ComparisonMode.Slider, caption: "Before the grade").Value.Caption == "Before the grade",
            "on an embed and a comparison too");

        Check.Section("Work / the case study in another language");

        var georgian = RichTextBlock.Create(0, Markdown.Create("## ქართულად\nგადათარგმნილი ტექსტი.").Value).Value;

        Check.Fails(BlockTranslation.Create("fr", new ContentBlock[] { georgian }), "translation.language",
            "only a supported language");
        Check.Fails(BlockTranslation.Create("ka", Array.Empty<ContentBlock>()), "translation.blocks_required",
            "and at least one block - dropping a translation is a delete, not an empty list");
        Check.Fails(BlockTranslation.Create("ka", new ContentBlock[] { georgian, georgian }), "work.blocks_invalid",
            "with the ids unique, as the piece's own are");

        var item = Some.WorkItem().Build();
        var translated = BlockTranslation.Create("KA", new ContentBlock[] { georgian }).Value;

        Check.Fails(item.SetBlockTranslation(translated), "translation.text_required",
            "blocks wait for the title and summary in that language, which decide the language a reader gets");
        Check.Fails(item.SetBlockTranslation(BlockTranslation.Create("en", new ContentBlock[] { georgian }).Value),
            "translation.primary", "and the piece's own language is written on the piece");

        item.SetTranslation(Translation.Create("ka", "სათაური", "მოკლე აღწერა.").Value);
        Check.Ok(item.SetBlockTranslation(translated), "with the title translated, the blocks follow");
        Check.True(item.BlocksIn("ka").Single() == georgian && item.BlocksIn("en").SequenceEqual(item.Blocks)
                   && item.BlocksIn(null).SequenceEqual(item.Blocks),
            "a Georgian reader gets the Georgian blocks, everybody else the piece's own");

        Check.Ok(item.RemoveBlockTranslation("ka"), "the blocks can go on their own");
        Check.True(item.BlocksIn("ka").SequenceEqual(item.Blocks) && item.Translations.Count == 1,
            "leaving the title and summary translated");
        Check.Fails(item.RemoveBlockTranslation("ka"), "translation.not_found", "and twice is refused");

        item.SetBlockTranslation(translated);
        Check.Ok(item.RemoveTranslation("ka"), "removing the language");
        Check.True(item.Translations.Count == 0 && item.BlockTranslations.Count == 0,
            "removes its title, summary and blocks together");
    }
}
