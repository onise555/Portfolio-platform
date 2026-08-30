using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.Domain.Composition;
using Folio.Domain.Portfolios;
using Folio.Domain.Work;
using Folio.Domain.Work.Facets;
using Folio.Infrastructure.Persistence;
using Folio.TestKit;

namespace Folio.Infrastructure.Tests;

/// <summary>
/// Each of the twenty-six reference sites is counted, and counted once.
///
/// <para>The guardrail suite proves the guard has declared every site the domain can hold. It
/// cannot prove the counting works: a site can be declared and then counted under the wrong
/// resource, or counted twice, or counted by a predicate that never matches. So every site here
/// gets its own id and must come back with exactly one usage. A site counted as media when it
/// holds a tool shows up as a zero and a two, not as a passing test.</para>
///
/// <para>One is the right number rather than "more than zero" for the same reason: the count is
/// shown to the owner as the number of places to go and fix before the delete will succeed, so a
/// double count sends them looking for something that is not there.</para>
/// </summary>
public static class ReferenceGuardTests
{
    public static async Task Run(SqliteHarness harness, FixedClock clock)
    {
        Check.Section("Reference guard / every site counts, and counts once");

        // One distinct id per site. Reusing one would let a site that is never counted hide
        // behind a site that is counted twice.
        var cover = MediaId.New();
        var inMediaBlock = MediaId.New();
        var before = MediaId.New();
        var after = MediaId.New();
        var filmVideo = MediaId.New();
        var filmPoster = MediaId.New();
        var systemClip = MediaId.New();
        var galleryImage = MediaId.New();
        var panelImage = MediaId.New();
        var deliveredShot = MediaId.New();
        var stepReference = MediaId.New();
        var stepOutput = MediaId.New();
        var avatar = MediaId.New();
        var certificate = MediaId.New();
        var productionVideo = MediaId.New();
        var designGallery = MediaId.New();

        var codeTech = TechnologyId.New();
        var skillTech = TechnologyId.New();
        var projectTech = TechnologyId.New();

        var filmTool = ToolId.New();
        var designTool = ToolId.New();
        var productionTool = ToolId.New();
        var designWorkTool = ToolId.New();

        var tag = TagId.New();
        var itemDiscipline = DisciplineId.New();
        var facetDiscipline = DisciplineId.New();

        var portfolioId = await Seed(harness, clock,
            new Ids(cover, inMediaBlock, before, after, filmVideo, filmPoster, systemClip,
                galleryImage, panelImage, deliveredShot, stepReference, stepOutput,
                avatar, certificate, productionVideo, designGallery,
                codeTech, skillTech, projectTech,
                filmTool, designTool, productionTool, designWorkTool,
                tag, itemDiscipline, facetDiscipline));

        await using var db = harness.NewContext();
        var guard = new ReferenceGuard(db);

        await Counts(guard, ReferencedResource.Media, new (string, MediaId)[]
        {
            ("WorkItem.CoverImage", cover),
            ("MediaBlock.Media", inMediaBlock),
            ("ComparisonBlock.Before", before),
            ("ComparisonBlock.After", after),
            ("FilmFacet.Video", filmVideo),
            ("FilmFacet.Poster", filmPoster),
            ("SystemNote.Clip", systemClip),
            ("GalleryItem.Media", galleryImage),
            ("Panel.Image", panelImage),
            ("Panel.DeliveredShot", deliveredShot),
            ("GenerationStep.References", stepReference),
            ("GenerationStep.Output", stepOutput),
            ("Profile.Avatar", avatar),
            ("CertificateEntry.Image", certificate),
            ("MediaProduction.Video", productionVideo),
            ("DesignWork.Gallery", designGallery)
        }.Select(x => (x.Item1, x.Item2.Value)).ToList());

        await Counts(guard, ReferencedResource.Technology, new (string, Guid)[]
        {
            ("CodeFacet.TechStack", codeTech.Value),
            ("SkillEmphasis.Technology", skillTech.Value),
            ("SoftwareProject.TechStack", projectTech.Value)
        });

        await Counts(guard, ReferencedResource.Tool, new (string, Guid)[]
        {
            ("FilmFacet.Tools", filmTool.Value),
            ("DesignFacet.Tools", designTool.Value),
            ("MediaProduction.Tools", productionTool.Value),
            ("DesignWork.Tools", designWorkTool.Value)
        });

        await Counts(guard, ReferencedResource.Tag, new (string, Guid)[]
        {
            ("WorkItem.Tags", tag.Value)
        });

        await Counts(guard, ReferencedResource.Discipline, new (string, Guid)[]
        {
            ("WorkItem.Disciplines", itemDiscipline.Value),
            ("DesignFacet.Discipline", facetDiscipline.Value)
        });

        // Nothing points at a fresh id, so a delete of it is allowed. Without this the whole
        // suite would pass if CountUsages simply returned one for everything.
        Check.True(await guard.CountUsages(ReferencedResource.Media, Guid.NewGuid(), default) == 0,
            "an unreferenced media asset reports no usages");
        Check.True(await guard.CountUsages(ReferencedResource.Discipline, Guid.NewGuid(), default) == 0,
            "an unreferenced discipline reports no usages");

        Check.True(portfolioId != default, "the reference fixture was persisted");
    }

    private static async Task Counts(
        ReferenceGuard guard, ReferencedResource resource, IReadOnlyList<(string Site, Guid Id)> sites)
    {
        foreach (var (site, id) in sites)
        {
            var count = await guard.CountUsages(resource, id, default);
            Check.True(count == 1,
                count == 1
                    ? $"{site} counts as one usage"
                    : $"{site} should count as one usage but counted {count}");
        }
    }

    private sealed record Ids(
        MediaId Cover, MediaId InMediaBlock, MediaId Before, MediaId After,
        MediaId FilmVideo, MediaId FilmPoster, MediaId SystemClip, MediaId GalleryImage,
        MediaId PanelImage, MediaId DeliveredShot, MediaId StepReference, MediaId StepOutput,
        MediaId Avatar, MediaId Certificate, MediaId ProductionVideo, MediaId DesignGallery,
        TechnologyId CodeTech, TechnologyId SkillTech, TechnologyId ProjectTech,
        ToolId FilmTool, ToolId DesignTool, ToolId ProductionTool, ToolId DesignWorkTool,
        TagId Tag, DisciplineId ItemDiscipline, DisciplineId FacetDiscipline);

    private static async Task<PortfolioId> Seed(SqliteHarness harness, FixedClock clock, Ids id)
    {
        await using var db = harness.NewContext();

        var profile = Profile.Create("Reference Fixture", avatar: id.Avatar).Value;
        var contact = ContactInfo.Create(EmailAddress.Create("fixture@example.com").Value).Value;
        var portfolio = Portfolio.Create(UserId.New(), Slug.Create("reference-fixture").Value, profile, contact).Value;

        portfolio.ReplaceCertificates(new[]
        {
            CertificateEntry.Create("Certified", "Issuer", new DateOnly(2026, 1, 1), image: id.Certificate).Value
        });
        portfolio.ReplaceSkillEmphases(new[]
        {
            SkillEmphasis.Create(id.SkillTech, SkillTier.Primary).Value
        });

        var period = DateRange.Create(new DateOnly(2026, 1, 1), null).Value;
        var aspect = AspectRatio.Create(16, 9).Value;

        var project = SoftwareProject.Create(portfolio.Id, "Reference Carrier",
            "Holds one reference of every kind the domain allows.",
            Slug.Create("reference-carrier").Value, period,
            new[] { id.ProjectTech }).Value;

        project.SetCover(id.Cover);
        project.ReplaceTags(new[] { id.Tag });
        project.ReplaceDisciplines(new[] { id.ItemDiscipline });
        project.ReplaceBlocks(new ContentBlock[]
        {
            MediaBlock.Create(0, id.InMediaBlock, MediaLayout.FullBleed).Value,
            ComparisonBlock.Create(1, id.Before, id.After, ComparisonMode.Slider).Value
        });

        project.ReplaceFacets(new WorkFacet[]
        {
            CodeFacet.Create(new[] { id.CodeTech }).Value,

            GameFacet.Create("Unity", new[] { Platform.Windows }, ReleaseStatus.Prototype,
                systems: new[]
                {
                    SystemNote.Create(0, "Ability system", "Problem", "Approach", clip: id.SystemClip).Value
                }).Value,

            FilmFacet.Create(FilmFormat.Trailer, ProductionRole.Editor,
                video: id.FilmVideo, poster: id.FilmPoster,
                duration: TimeSpan.FromMinutes(1), tools: new[] { id.FilmTool }).Value,

            SequenceFacet.Create(new[]
                {
                    Panel.Create(0, id.PanelImage, "1A", deliveredShot: id.DeliveredShot).Value,
                    Panel.Create(1, MediaId.New(), "2A").Value,
                    Panel.Create(2, MediaId.New(), "3A").Value
                }, aspect).Value,

            GalleryFacet.Create(new[] { GalleryItem.Create(0, id.GalleryImage).Value }).Value,

            DesignFacet.Create(id.FacetDiscipline, tools: new[] { id.DesignTool }).Value,

            ProvenanceFacet.Create(new[]
            {
                GenerationStep.Create(0, StepKind.Still, "Kling",
                    references: new[] { id.StepReference }, output: id.StepOutput).Value
            }).Value
        });

        var production = MediaProduction.Create(portfolio.Id, "Reference Production",
            "A production carrying a video and a tool.",
            Slug.Create("reference-production").Value, period,
            id.ProductionVideo, TimeSpan.FromMinutes(2), ProductionRole.Director,
            new[] { id.ProductionTool }).Value;

        var design = DesignWork.Create(portfolio.Id, "Reference Design",
            "Design work carrying a gallery image and a tool.",
            Slug.Create("reference-design").Value, period,
            DesignDiscipline.Graphic,
            new[] { id.DesignGallery }, new[] { id.DesignWorkTool }).Value;

        db.Portfolios.Add(portfolio);
        db.WorkItems.Add(project);
        db.WorkItems.Add(production);
        db.WorkItems.Add(design);
        await db.SaveChangesAsync();

        return portfolio.Id;
    }
}
