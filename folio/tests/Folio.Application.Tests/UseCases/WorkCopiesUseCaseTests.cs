using Folio.Application.Contracts;
using Folio.Application.Work;
using Folio.Domain.Common;
using Folio.Domain.Media;
using Folio.Domain.Work;
using Folio.Domain.Work.Facets;
using Folio.TestKit;

namespace Folio.Application.Tests;

/// <summary>
/// A piece written again: the case study in another language, a draft copy started from it, the
/// languages the owner's list reports per piece, and the lead a card plays.
/// </summary>
public static class WorkCopiesUseCaseTests
{
    public static async Task Run()
    {
        var w = new TestWorld();

        var owner = Some.User().WithEmail("copies-owner@example.com").Build();
        var stranger = Some.User().WithEmail("copies-stranger@example.com").Build();
        w.Users.Items[owner.Id] = owner;
        w.Users.Items[stranger.Id] = stranger;

        var portfolio = Some.Portfolio().OwnedBy(owner.Id).At("copies").Build();
        w.Portfolios.Items[portfolio.Id] = portfolio;

        var tag = TagId.New();
        var original = Some.WorkItem().In(portfolio.Id).At("signal-loss").Titled("Signal Loss").WithFilm().Published(w.Clock).Build();
        original.ReplaceBlocks(new ContentBlock[]
        {
            RichTextBlock.Create(0, Markdown.Create("## The film\nWhat it is about.").Value).Value,
            CodeBlock.Create(1, "glsl", "void main() {}", caption: "The grain shader.").Value,
        });
        original.ReplaceTags(new[] { tag });
        w.Work.Items[original.Id] = original;

        Check.Section("Work / the case study in another language");

        var translate = new SetWorkItemBlockTranslationHandler(w.Work, w.Portfolios, w.Uow);
        var georgian = new[]
        {
            new BlockDto("RichText", Markdown: "## ფილმი\nრაზეა."),
            new BlockDto("Code", Language: "glsl", Code: "void main() {}", Caption: "მარცვლის შეიდერი."),
        };

        Check.Fails(await translate.Handle(new SetWorkItemBlockTranslationCommand(stranger.Id.Value, original.Id.Value, "ka", georgian), default),
            "portfolio.forbidden", "only the owner translates a piece");
        Check.Fails(await translate.Handle(new SetWorkItemBlockTranslationCommand(owner.Id.Value, original.Id.Value, "ka", georgian), default),
            "translation.text_required", "the blocks wait for the title and summary in that language");

        original.SetTranslation(Translation.Create("ka", "სიგნალის დაკარგვა", "მოკლე ფილმი.").Value);
        Check.Ok(await translate.Handle(new SetWorkItemBlockTranslationCommand(owner.Id.Value, original.Id.Value, "ka", georgian), default),
            "with the title translated, the case study follows");

        var read = WorkItemProjection.ToDto(original, language: "ka");
        Check.True(read.Title == "სიგნალის დაკარგვა" && read.Blocks.Count == 2
                   && read.Blocks[1].Caption == "მარცვლის შეიდერი." && read.Blocks[0].Markdown!.Contains("ფილმი", StringComparison.Ordinal),
            "a Georgian reader gets the Georgian title and the Georgian blocks, captions included");
        Check.True(WorkItemProjection.ToDto(original, language: "en").Blocks[1].Caption == "The grain shader.",
            "and an English reader the piece's own");

        var remove = new RemoveWorkItemBlockTranslationHandler(w.Work, w.Portfolios, w.Uow);
        Check.Ok(await remove.Handle(new RemoveWorkItemBlockTranslationCommand(owner.Id.Value, original.Id.Value, "ka"), default),
            "the translated blocks can go on their own");
        Check.Fails(await remove.Handle(new RemoveWorkItemBlockTranslationCommand(owner.Id.Value, original.Id.Value, "ka"), default),
            "translation.not_found", "and are not there to remove twice");
        Check.Fails(await translate.Handle(new SetWorkItemBlockTranslationCommand(owner.Id.Value, original.Id.Value, "ka", Array.Empty<BlockDto>()), default),
            "translation.blocks_required", "an empty list is refused rather than read as a delete");

        Check.Section("Work / a draft copy started from a piece");

        var duplicate = new DuplicateWorkItemHandler(w.Work, w.Portfolios, w.Uow);
        Check.Fails(await duplicate.Handle(new DuplicateWorkItemCommand(stranger.Id.Value, original.Id.Value), default),
            "portfolio.forbidden", "only the owner copies their own piece");

        var first = await duplicate.Handle(new DuplicateWorkItemCommand(owner.Id.Value, original.Id.Value), default);
        Check.True(first.IsSuccess, $"the owner copies a published piece ({(first.IsFailure ? first.Error.Code : "ok")})");
        var copy = w.Work.Items[new WorkItemId(first.Value)];
        Check.True(copy.Slug.Value == "signal-loss-copy" && copy.Title == "Signal Loss (copy)"
                   && copy.State == PublicationState.Draft && copy.PublishedAt is null,
            "as an unpublished draft at signal-loss-copy");
        Check.True(copy.Blocks.Count == 2 && copy.Blocks.Select(b => b.Id).Intersect(original.Blocks.Select(b => b.Id)).Any() == false
                   && ((CodeBlock)copy.Blocks[1]).Caption == "The grain shader.",
            "with the same blocks under new ids, so nothing anchored to the original moves");
        Check.True(copy.Facet<FilmFacet>() is not null && copy.Tags.SequenceEqual(original.Tags)
                   && copy.Disciplines.SequenceEqual(original.Disciplines) && copy.CoverImage == original.CoverImage,
            "and its facets, tags, practices and cover");
        Check.True(copy.Translations.Count == 0 && copy.Seo.MetaTitle is null,
            "but not its translations or SEO, which describe the original");

        var second = await duplicate.Handle(new DuplicateWorkItemCommand(owner.Id.Value, original.Id.Value), default);
        Check.True(w.Work.Items[new WorkItemId(second.Value)].Slug.Value == "signal-loss-copy-2",
            "a second copy takes the next free address");

        var crowded = Some.WorkItem().In(portfolio.Id).At("crowded").Build();
        w.Work.Items[crowded.Id] = crowded;
        for (var n = 1; n <= 50; n++)
        {
            var taken = Some.WorkItem().In(portfolio.Id).At(n == 1 ? "crowded-copy" : $"crowded-copy-{n}").Build();
            w.Work.Items[taken.Id] = taken;
        }
        Check.Fails(await duplicate.Handle(new DuplicateWorkItemCommand(owner.Id.Value, crowded.Id.Value), default),
            "work.copy_slug_taken", "and when every copy address is taken it says so instead of guessing");

        Check.Section("Work / the owner's list says which languages each piece has");

        var listed = await new ListWorkItemsHandler(w.Portfolios, w.Work).Handle(
            new ListWorkItemsQuery(owner.Id.Value, portfolio.Id.Value, null, null, null, null, 100), default);
        Check.True(listed.IsSuccess
                   && listed.Value.Items.Single(i => i.Id == original.Id.Value).Translations.SequenceEqual(new[] { "ka" })
                   && listed.Value.Items.Single(i => i.Id == copy.Id.Value).Translations.Count == 0,
            "the translations screen reads every piece's languages from the list");

        Check.Section("Work / what a card leads with");

        var clip = MediaAsset.Create(owner.Id, MediaKind.Video, "lead/clip.mp4", "The opening shot", durationMs: 720_000).Value;
        var still = MediaAsset.Create(owner.Id, MediaKind.Image, "lead/poster.jpg", "A still").Value;
        var cover = MediaAsset.Create(owner.Id, MediaKind.Image, "lead/cover.jpg", "The cover").Value;
        var assets = new[] { clip, still, cover }.ToDictionary(a => a.Id);

        var film = FilmFacet.Create(FilmFormat.ShortFilm, ProductionRole.Director, clip.Id, still.Id, duration: TimeSpan.FromMinutes(12)).Value;
        var lead = LeadMedia.Choose(new WorkFacet[] { film }, cover.Id, assets);
        Check.True(lead is { Kind: "Video" } && lead.Media.Url == "/media/lead/clip.mp4" && lead.Poster!.Url == "/media/lead/poster.jpg",
            "a film with a clip leads with the clip, its poster before it plays");

        var silent = FilmFacet.Create(FilmFormat.ShortFilm, ProductionRole.Director, null, null).Value;
        Check.True(LeadMedia.Choose(new WorkFacet[] { silent }, cover.Id, assets) is { Kind: "Image", Poster: null } image
                   && image.Media.Url == "/media/lead/cover.jpg",
            "a film without one leads with its cover");
        Check.True(LeadMedia.Choose(new WorkFacet[] { film }, cover.Id, new Dictionary<MediaId, MediaAsset> { [cover.Id] = cover }) is { Kind: "Image" },
            "a clip whose file is gone is skipped, not answered as a broken reference");
        Check.True(LeadMedia.Choose(Array.Empty<WorkFacet>(), null, assets) is null, "and a piece with no image leads with nothing");
    }
}
