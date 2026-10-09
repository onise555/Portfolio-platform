using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.Domain.Composition;
using Folio.Domain.Content;
using Folio.Domain.Feedbacks;
using Folio.Domain.Media;
using Folio.Domain.Portfolios;
using Folio.Domain.Sharing;
using Folio.Domain.Taxonomy;
using Folio.Domain.Threads;
using Folio.Domain.Users;
using Folio.Domain.Work;
using Folio.Domain.Work.Facets;
using Folio.Infrastructure.Persistence;
using Folio.TestKit;

namespace Folio.Infrastructure.Tests;

/// <summary>
/// Each of the twenty-five reference sites is counted, and counted once.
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
        var gameTrailer = MediaId.New();
        var boardPicture = MediaId.New();
        var galleryImage = MediaId.New();
        var socialCard = MediaId.New();
        var panelImage = MediaId.New();
        var deliveredShot = MediaId.New();
        var stepReference = MediaId.New();
        var stepOutput = MediaId.New();
        var avatar = MediaId.New();
        var certificate = MediaId.New();

        var codeTech = TechnologyId.New();
        var skillTech = TechnologyId.New();

        var filmTool = ToolId.New();
        var designTool = ToolId.New();

        var tag = TagId.New();
        var itemDiscipline = DisciplineId.New();
        var facetDiscipline = DisciplineId.New();
        var sectionDiscipline = DisciplineId.New();
        var skillDiscipline = DisciplineId.New();
        var threadDiscipline = DisciplineId.New();
        var jobDiscipline = DisciplineId.New();
        var degreeDiscipline = DisciplineId.New();
        var certificateDiscipline = DisciplineId.New();
        var jobLogo = MediaId.New();
        var degreeLogo = MediaId.New();
        var techMark = MediaId.New();
        var toolMark = MediaId.New();
        var videoPoster = MediaId.New();

        var portfolioId = await Seed(harness, clock,
            new Ids(cover, inMediaBlock, before, after, filmVideo, filmPoster, systemClip, gameTrailer, boardPicture,
                galleryImage, panelImage, deliveredShot, stepReference, stepOutput,
                avatar, certificate, socialCard, codeTech, skillTech, filmTool, designTool,
                tag, itemDiscipline, facetDiscipline,
                sectionDiscipline, skillDiscipline, threadDiscipline,
                jobDiscipline, degreeDiscipline, certificateDiscipline, jobLogo, degreeLogo, techMark, toolMark, videoPoster));

        await using var db = harness.NewContext();
        var guard = new ReferenceGuard(db);

        // The list behind the count, read from the same fixture: every site the guard counts
        // once is named as exactly one place, so "used in 1 place" always has a place to show.
        var reader = new UsageReader(db);

        await Counts(guard, reader, ReferencedResource.Media, new (string, MediaId)[]
        {
            ("WorkItem.CoverImage", cover),

            // The picture a shared link shows. It is the newest site and the one that arrived
            // with a trap: Seo also holds the meta title and description, so treating the whole
            // property as a media source would have put a MediaReferences round trip on every
            // description edit. Counted here, and paid for only when the image itself changes.
            ("SeoMetadata.OgImage", socialCard),
            ("MediaBlock.Media", inMediaBlock),
            ("ComparisonBlock.Before", before),
            ("ComparisonBlock.After", after),
            ("FilmFacet.Video", filmVideo),
            ("FilmFacet.Poster", filmPoster),
            ("GameFacet.Trailer", gameTrailer),
            ("BoardItem.Media", boardPicture),
            ("SystemNote.Clip", systemClip),
            ("GalleryItem.Media", galleryImage),
            ("Panel.Image", panelImage),
            ("Panel.DeliveredShot", deliveredShot),
            ("GenerationStep.References", stepReference),
            ("GenerationStep.Output", stepOutput),
            ("Profile.Avatar", avatar),
            ("CertificateEntry.Image", certificate),
            ("ExperienceEntry.Logo", jobLogo),
            ("EducationEntry.Logo", degreeLogo),
            ("Technology.Mark", techMark),
            ("Tool.Mark", toolMark),
            ("MediaAsset.Poster", videoPoster)
        }.Select(x => (x.Item1, x.Item2.Value)).ToList());

        await Counts(guard, reader, ReferencedResource.Technology, new (string, Guid)[]
        {
            ("CodeFacet.TechStack", codeTech.Value),
            ("SkillEmphasis.Technology", skillTech.Value)
        });

        await Counts(guard, reader, ReferencedResource.Tool, new (string, Guid)[]
        {
            ("FilmFacet.Tools", filmTool.Value),
            ("DesignFacet.Tools", designTool.Value)
        });

        await Counts(guard, reader, ReferencedResource.Tag, new (string, Guid)[]
        {
            ("WorkItem.Tags", tag.Value)
        });

        await Counts(guard, reader, ReferencedResource.Discipline, new (string, Guid)[]
        {
            ("WorkItem.Disciplines", itemDiscipline.Value),
            ("DesignFacet.Discipline", facetDiscipline.Value),
            ("WorkFilter.Disciplines", sectionDiscipline.Value),
            ("SkillEmphasis.Disciplines", skillDiscipline.Value),
            ("ThreadEvidence.Discipline", threadDiscipline.Value),
            // The history. A job, a degree and a certificate can each name a practice now, which
            // is how a filtered link narrows the CV underneath the work - and each is therefore a
            // reason a practice cannot simply be deleted.
            ("ExperienceEntry.Disciplines", jobDiscipline.Value),
            ("EducationEntry.Disciplines", degreeDiscipline.Value),
            ("CertificateEntry.Disciplines", certificateDiscipline.Value)
        });

        // Nothing points at a fresh id, so a delete of it is allowed. Without this the whole
        // suite would pass if CountUsages simply returned one for everything.
        Check.True(await guard.CountUsages(ReferencedResource.Media, Guid.NewGuid(), default) == 0,
            "an unreferenced media asset reports no usages");
        Check.True(await guard.CountUsages(ReferencedResource.Discipline, Guid.NewGuid(), default) == 0,
            "an unreferenced discipline reports no usages");
        Check.True((await reader.Find(ReferencedResource.Media, Guid.NewGuid(), default)).Count == 0
                   && (await reader.Find(ReferencedResource.Tag, Guid.NewGuid(), default)).Count == 0,
            "and names no places");

        var batch = await guard.CountMediaUsages(new[] { cover.Value, inMediaBlock.Value, Guid.NewGuid() }, default);
        Check.True(batch[cover.Value] == 1 && batch[inMediaBlock.Value] == 1 && batch.Values.Count(v => v == 0) == 1,
            "a library page's usage counts come back in one grouped read, unused assets at zero");

        var coverPlace = (await reader.Find(ReferencedResource.Media, cover.Value, default)).Single();
        Check.True(coverPlace is { Kind: "WorkItem", Field: "coverImage" },
            $"a cover is named as the piece's coverImage ({coverPlace.Kind}/{coverPlace.Field})");
        var skillPlace = (await reader.Find(ReferencedResource.Technology, skillTech.Value, default)).Single();
        Check.True(skillPlace is { Kind: "Skill", Field: "skills" } && skillPlace.Id == portfolioId.Value,
            "and a skill as the portfolio's skills, by the portfolio's id, since a skill has none of its own");

        Check.True(portfolioId != default, "the reference fixture was persisted");

        Check.Section("Portfolio / a face's short label and audience survive the round trip");

        await using (var write = harness.NewContext())
        {
            var portfolio = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions
                .FirstAsync(write.Portfolios, p => p.Id == portfolioId);
            Check.Ok(portfolio.ReplaceProfessions(new[]
            {
                Profession.Create(Slug.Create("engineer").Value, "Backend engineer", null, new[] { jobDiscipline }, true,
                    "Backend", Folio.Domain.Sharing.AudienceLens.Engineer).Value,
            }, clock), "a face is written with a short label and an audience");
            await write.SaveChangesAsync();
        }

        await using (var read = harness.NewContext())
        {
            var portfolio = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions
                .FirstAsync(read.Portfolios, p => p.Id == portfolioId);
            Check.True(portfolio.Professions.Single() is { ShortLabel: "Backend", Lens: Folio.Domain.Sharing.AudienceLens.Engineer },
                "and reads back with both, from the portfolio's JSON");
        }
    }

    private static async Task Counts(
        ReferenceGuard guard, UsageReader reader, ReferencedResource resource, IReadOnlyList<(string Site, Guid Id)> sites)
    {
        foreach (var (site, id) in sites)
        {
            var count = await guard.CountUsages(resource, id, default);
            Check.True(count == 1,
                count == 1
                    ? $"{site} counts as one usage"
                    : $"{site} should count as one usage but counted {count}");

            var named = await reader.Find(resource, id, default);
            Check.True(named.Count == 1 && named[0].Title.Length > 0 && named[0].Field.Length > 0,
                named.Count == 1
                    ? $"and is named as one place: {named[0].Kind} \"{named[0].Title}\" at {named[0].Field}"
                    : $"{site} should be named as one place but was named {named.Count} times: "
                      + string.Join("; ", named.Select(n => $"{n.Kind}/{n.Field}")));

            // The number on the vocabulary list's row: the same place, counted from the same read.
            if (resource == ReferencedResource.Media) continue;
            var row = (await reader.Count(resource, new[] { id, Guid.NewGuid() }, default)).ToList();
            Check.True(row.Count == 2 && row[0] is { Places: 1 } && row[0].Id == id && row[1].Places == 0,
                row.Count == 2 && row[0].Places == 1
                    ? "and the list's row says 1 place, beside an unused entry's 0"
                    : $"{site}'s row should say 1 place but said {(row.Count > 0 ? row[0].Places : -1)}");
        }
    }

    private sealed record Ids(
        MediaId Cover, MediaId InMediaBlock, MediaId Before, MediaId After,
        MediaId FilmVideo, MediaId FilmPoster, MediaId SystemClip, MediaId GameTrailer, MediaId BoardPicture, MediaId GalleryImage,
        MediaId PanelImage, MediaId DeliveredShot, MediaId StepReference, MediaId StepOutput,
        MediaId Avatar, MediaId Certificate, MediaId SocialCard,
        TechnologyId CodeTech, TechnologyId SkillTech,
        ToolId FilmTool, ToolId DesignTool,
        TagId Tag, DisciplineId ItemDiscipline, DisciplineId FacetDiscipline,
        DisciplineId SectionDiscipline, DisciplineId SkillDiscipline, DisciplineId ThreadDiscipline,
        DisciplineId JobDiscipline, DisciplineId DegreeDiscipline, DisciplineId CertificateDiscipline,
        MediaId JobLogo, MediaId DegreeLogo, MediaId TechMark, MediaId ToolMark, MediaId VideoPoster);

    private static async Task<PortfolioId> Seed(SqliteHarness harness, FixedClock clock, Ids id)
    {
        await using var db = harness.NewContext();

        var profile = Profile.Create("Reference Fixture", avatar: id.Avatar).Value;
        var contact = ContactInfo.Create(EmailAddress.Create("fixture@example.com").Value).Value;
        var portfolio = Portfolio.Create(UserId.New(), Slug.Create("reference-fixture").Value, profile, contact).Value;

        portfolio.ReplaceCertificates(new[]
        {
            CertificateEntry.Create("Certified", "Issuer", new DateOnly(2026, 1, 1), image: id.Certificate,
                disciplines: new[] { id.CertificateDiscipline }).Value
        }, clock);

        var employment = DateRange.Create(new DateOnly(2024, 1, 1), null).Value;

        portfolio.ReplaceExperience(new[]
        {
            ExperienceEntry.Create("Engineer", "Somewhere", employment,
                disciplines: new[] { id.JobDiscipline }, logo: id.JobLogo).Value
        }, clock);

        portfolio.ReplaceEducation(new[]
        {
            EducationEntry.Create("An institution", "A program", employment,
                disciplines: new[] { id.DegreeDiscipline }, logo: id.DegreeLogo).Value
        }, clock);
        portfolio.ReplaceSkillEmphases(new[]
        {
            SkillEmphasis.Create(id.SkillTech, SkillTier.Primary,
                disciplines: new[] { id.SkillDiscipline }).Value
        }, clock);

        // A section that filters on a discipline is the quiet reference: deleting the discipline
        // does not error anywhere, it empties a band of the front page.
        portfolio.ReplaceSections(new[]
        {
            new PortfolioSection(SectionKind.Work, Slug.Create("filtered").Value, 0, true, null,
                WorkFilter.Create(disciplines: new[] { id.SectionDiscipline }).Value)
        }, clock);

        var period = DateRange.Create(new DateOnly(2026, 1, 1), null).Value;
        var aspect = AspectRatio.Create(16, 9).Value;

        var project = WorkItem.Create(portfolio.Id, "Reference Carrier",
            "Holds one reference of every kind the domain allows.",
            Slug.Create("reference-carrier").Value, period,
            new[] { id.ItemDiscipline }).Value;

        project.SetCover(id.Cover);
        project.UpdateSeo(SeoMetadata.Create("Carrier", "One of everything.", id.SocialCard).Value);
        project.ReplaceTags(new[] { id.Tag });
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
                },
                trailer: id.GameTrailer).Value,

            BoardsFacet.Create(new[]
            {
                Board.Create(Guid.NewGuid(), "Characters", 0,
                    new[] { BoardItem.Create(0, id.BoardPicture, "The keeper").Value }).Value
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

        // A throughline that loses a discipline can fall below the two it needs to exist at all.
        var thread = Domain.Threads.Thread.Create(portfolio.Id, Slug.Create("pipelines").Value, "Pipelines",
            "One shape of thinking, proved in more than one practice.", 0,
            new[]
            {
                Domain.Threads.ThreadEvidence.Create(project.Id, id.ThreadDiscipline, "Asset pipeline.").Value,
                Domain.Threads.ThreadEvidence.Create(WorkItemId.New(), DisciplineId.New(), "CI/CD.").Value
            }).Value;

        // The vocabulary's own marks: a technology and a tool each drawing a library image.
        var marked = Technology.Create("Zig", "zig", TechCategory.Language).Value;
        Check.Ok(marked.SetPresentation(null, null, id.TechMark), "a technology with a mark of its own");
        var markedTool = Tool.Create("Audacity", "audacity", ToolCategory.Audio).Value;
        Check.Ok(markedTool.SetPresentation(null, null, id.ToolMark), "a tool with a mark of its own");

        // A video with a still of its own: the one reference an asset itself holds.
        var clip = MediaAsset.Create(UserId.New(), MediaKind.Video, "clips/trailer.mp4", null, durationMs: 9_000).Value;
        Check.Ok(clip.SetPoster(id.VideoPoster), "a video with a poster");

        db.MediaAssets.Add(clip);
        db.Technologies.Add(marked);
        db.Tools.Add(markedTool);
        db.Threads.Add(thread);
        db.Portfolios.Add(portfolio);
        db.WorkItems.Add(project);
        await db.SaveChangesAsync();

        return portfolio.Id;
    }

    /// <summary>
    /// BUILD-PLAN P9's verification: the guard counts, it does not load.
    ///
    /// <para>This used to read every work item, portfolio, collection and settings row with all
    /// of their JSON on every delete. The number below is what stops that returning: a regression
    /// would show up here as a count that climbed, long before anybody noticed a slow delete.</para>
    /// </summary>
    public static async Task Budget(SqliteHarness harness)
    {
        Check.Section("ReferenceGuard / counts in SQL rather than loading");

        await using var db = harness.NewContext();
        var guard = new ReferenceGuard(db);

        foreach (var (resource, budget) in new[]
        {
            (ReferencedResource.Media, 1),        // one COUNT over MediaReferences
            (ReferencedResource.Tool, 1),         // one COUNT over WorkItemTools
            (ReferencedResource.Technology, 2),   // the projection, plus the single portfolio row
            (ReferencedResource.Tag, 2),
            (ReferencedResource.Discipline, 5),   // projection, links, threads, portfolio
            // Eight sites across six tables: two are real columns and count in SQL, and four are
            // JSON that has to be read - the portfolio, the threads, the links and the feedback.
            (ReferencedResource.WorkItem, 6),
        })
        {
            var counter = QueryCountingInterceptor.Begin();

            try
            {
                await guard.CountUsages(resource, Guid.NewGuid(), default);
            }
            finally
            {
                QueryCountingInterceptor.End();
            }

            Check.True(counter.Count <= budget,
                counter.Count <= budget
                    ? $"counting {resource} usages ran {counter.Count} quer(ies), within {budget}"
                    : $"counting {resource} usages ran {counter.Count} queries against a budget of "
                      + $"{budget} - it is loading again: {string.Join(" | ", counter.Statements.Take(3))}");
        }
    }

    /// <summary>
    /// The eight places a work item is pointed at, each counted once.
    ///
    /// <para><c>WorkItemId</c> was not among the id types the guardrail walked for, so none of
    /// these sites was ever looked for and none was ever counted. Five of them were also never
    /// released when the item was deleted. Declaring them without exercising the counting would
    /// be the same omission wearing a different hat, so each site gets its own id here and must
    /// come back with exactly one usage - a site counted under the wrong branch shows up as a
    /// zero and a two rather than as a passing test.</para>
    /// </summary>
    public static async Task WorkItemSites(SqliteHarness harness, FixedClock clock)
    {
        Check.Section("Reference guard / a work item is counted everywhere it is pointed at");

        var inShowcase = WorkItemId.New();
        var asEvidence = WorkItemId.New();
        var highlighted = WorkItemId.New();
        var scopedTo = WorkItemId.New();
        var snapshotted = WorkItemId.New();
        var collected = WorkItemId.New();
        var reviewed = WorkItemId.New();
        var cited = WorkItemId.New();
        var onCv = WorkItemId.New();

        PortfolioId portfolioId;

        await using (var db = harness.NewContext())
        {
            var owner = User.Register(
                EmailAddress.Create("sites@example.com").Value, "Owner", UserRole.Owner, clock).Value;

            var portfolio = Portfolio.Create(
                owner.Id, Slug.Create("sites").Value,
                Profile.Create("Owner", "Developer").Value,
                ContactInfo.Create(EmailAddress.Create("sites@example.com").Value).Value).Value;

            Check.Ok(portfolio.SetShowcase(new[] { inShowcase }, clock), "one item is in the showcase");
            Check.Ok(portfolio.ReplaceSkillEmphases(new[]
            {
                SkillEmphasis.Create(TechnologyId.New(), SkillTier.Primary,
                    evidence: new[] { asEvidence }).Value,
            }, clock), "another is a skill's evidence");
            Check.Ok(portfolio.UpdateCvSettings(CvLens.Client,
                CvLensSettings.Create(projects: new[] { onCv }).Value, clock), "a third is put forward on the client's CV");

            var link = ShareLink.Create(
                portfolio.Id, "Highlights", clock.UtcNow.AddDays(1), clock,
                highlighted: new[] { highlighted }).Value.Link;

            var scoped = ShareLink.Create(
                portfolio.Id, "One piece only", clock.UtcNow.AddDays(1), clock,
                scopedTo: scopedTo).Value.Link;

            var snapshot = ContentSnapshot.ForWorkItem(
                snapshotted, 1, "{}", owner.Id, clock).Value;

            // A Board, because it is the only kind that may name a work item - and the only kind
            // that must. That invariant is why the cleanup deletes the board rather than clearing
            // the field: this fixture is what caught the first attempt doing the latter.
            var collection = Domain.Media.MediaCollection.Create(
                owner.Id, "Shot board", Domain.Media.MediaCollectionKind.Board, collected).Value;

            var feedback = Feedback.Import(
                portfolio.Id, FeedbackTarget.ForWorkItem(reviewed), FeedbackKind.Testimonial,
                Author.Create("A reader", null, null).Value, null,
                FeedbackBody.Create("It reads well and it loads fast.").Value, clock).Value;

            var thread = Domain.Threads.Thread.Create(
                portfolio.Id, Slug.Create("a-throughline").Value, "A throughline",
                "These pieces argue one thing.", 0,
                new[]
                {
                    ThreadEvidence.Create(cited, DisciplineId.New(), "It carries the claim.").Value,
                    // Two, because a throughline carries at least two - one piece is a link, not
                    // an argument. The counting below is per id, so the second one changes nothing
                    // except making the thread legal.
                    ThreadEvidence.Create(WorkItemId.New(), DisciplineId.New(), "So does this.").Value,
                }).Value;

            db.Users.Add(owner);
            db.Portfolios.Add(portfolio);
            db.ShareLinks.AddRange(link, scoped);
            db.ContentSnapshots.Add(snapshot);
            db.MediaCollections.Add(collection);
            db.Feedbacks.Add(feedback);
            db.Threads.Add(thread);
            await db.SaveChangesAsync();

            portfolioId = portfolio.Id;
        }

        await using (var db = harness.NewContext())
        {
            var guard = new ReferenceGuard(db);

            foreach (var (id, site) in new[]
            {
                (inShowcase, "Portfolio.Showcase"),
                (asEvidence, "SkillEmphasis.Evidence"),
                (onCv, "CvLensSettings.Projects"),
                (highlighted, "ShareLink.Highlighted"),
                (scopedTo, "ShareLink.ScopedTo"),
                (snapshotted, "ContentSnapshot.WorkItem"),
                (collected, "MediaCollection.WorkItem"),
                (reviewed, "FeedbackTarget.WorkItemId"),
                (cited, "ThreadEvidence.Work"),
            })
            {
                var count = await guard.CountUsages(ReferencedResource.WorkItem, id.Value, default);
                Check.True(count == 1, $"{site} counts exactly once (got {count})");
            }

            var unreferenced = await guard.CountUsages(
                ReferencedResource.WorkItem, Guid.NewGuid(), default);

            Check.True(unreferenced == 0,
                $"and an item nothing points at counts zero (got {unreferenced})");

            _ = portfolioId;
        }
    }
}
