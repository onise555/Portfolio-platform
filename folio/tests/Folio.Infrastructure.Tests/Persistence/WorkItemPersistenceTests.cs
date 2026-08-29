using Folio.Domain.Common;
using Folio.Domain.Work;
using Folio.TestKit;
using Microsoft.EntityFrameworkCore;

namespace Folio.Infrastructure.Tests;

public static class WorkItemPersistenceTests
{
    public static async Task<WorkItemId> Run(SqliteHarness harness, FixedClock clock, PortfolioId portfolioId)
    {
        Check.Section("Work item TPH + blocks");

        WorkItemId projectId;
        var coverId = MediaId.New();

        await using (var db = harness.NewContext())
        {
            var project = SoftwareProject.Create(portfolioId, "Subtitle Translator",
                "Chrome MV3 extension with a shared translation memory.",
                Slug.Create("subtitle-translator").Value,
                DateRange.Create(new DateOnly(2025, 4, 1), null).Value,
                new[] { TechnologyId.New(), TechnologyId.New() },
                WebUrl.Create("https://github.com/onise/subtitle-translator").Value).Value;

            project.SetCover(coverId);
            project.ReplaceBlocks(new ContentBlock[]
            {
                RichTextBlock.Create(0, Markdown.Create("## Problem\nGeorgian subtitles are rare.").Value).Value,
                CodeBlock.Create(1, "csharp", "var x = 1;", "1-1").Value,
                MetricsBlock.Create(2, new[] { new Metric("Tests", "392", null) }).Value,
                DecisionBlock.Create(3, "Why D1", "Needed shared memory", "Cloudflare D1", "Vendor lock-in").Value
            });
            project.Publish(clock);

            var media = MediaProduction.Create(portfolioId, "CEO Ep4", "Vertical AI drama episode.",
                Slug.Create("ceo-ep4").Value,
                DateRange.Create(new DateOnly(2026, 3, 1), new DateOnly(2026, 4, 1)).Value,
                MediaId.New(), TimeSpan.FromMinutes(3), ProductionRole.FullProduction,
                client: new ClientRef("Chris Berkenkamp")).Value;

            db.WorkItems.Add(project);
            db.WorkItems.Add(media);
            await db.SaveChangesAsync();
            projectId = project.Id;
        }

        await using (var db = harness.NewContext())
        {
            var loaded = await db.WorkItems.FirstAsync(w => w.Id == projectId);
            Check.True(loaded is SoftwareProject, "TPH resolved the concrete type");

            var project = (SoftwareProject)loaded;
            Check.True(project.TechStack.Count == 2, "tech stack restored");
            Check.True(project.RepositoryUrl!.Value.EndsWith("subtitle-translator"), "repository url restored");
            Check.True(project.Blocks.Count == 4, "all four blocks restored");
            Check.True(project.Blocks[0] is RichTextBlock && project.Blocks[3] is DecisionBlock,
                "block types preserved in order");
            Check.True(((CodeBlock)project.Blocks[1]).HighlightRange == "1-1", "code block details restored");
            Check.True(project.CoverImage == coverId, "cover id restored");

            var media = await db.WorkItems.OfType<MediaProduction>().FirstAsync();
            Check.True(media.Client!.Name == "Chris Berkenkamp" && media.Duration == TimeSpan.FromMinutes(3),
                "media production fields restored");

            var published = await db.WorkItems
                .Where(w => w.PortfolioId == portfolioId && w.State == PublicationState.Published)
                .CountAsync();
            Check.True(published == 1, "published filter queries in SQL, not memory");
        }

        return projectId;
    }
}
