using Folio.Application.Abstractions;
using Folio.Application.Contracts;
using Folio.Application.Work;
using Folio.Domain.Common;
using Folio.Domain.Work;
using Folio.Domain.Work.Facets;
using Folio.TestKit;

namespace Folio.Application.Tests;

/// <summary>SPEC §3.5: a repository address in, a draft of the piece out, and the owner's yes creates it.</summary>
public static class RepositoryDraftUseCaseTests
{
    public static async Task Run(TestWorld w, Guid owner, Guid portfolioId)
    {
        Check.Section("Repository draft / README and languages into a draft");

        var reader = new ScriptedReader();
        var draft = new DraftFromRepositoryHandler(w.Portfolios, reader, w.Clock);

        Check.Fails(await draft.Handle(new DraftFromRepositoryCommand(Guid.NewGuid(), portfolioId, "https://github.com/onise/ledger"), default),
            "portfolio.forbidden", "a stranger cannot draft into somebody's portfolio");
        Check.Fails(await draft.Handle(new DraftFromRepositoryCommand(owner, portfolioId, "not a url"), default),
            "url.invalid", "an address that is not one is refused as one");
        Check.Fails(await draft.Handle(new DraftFromRepositoryCommand(owner, portfolioId, "https://gitlab.com/onise/ledger"), default),
            "repository.unsupported_host", "a host this system does not read says so");
        Check.Fails(await draft.Handle(new DraftFromRepositoryCommand(owner, portfolioId, "https://github.com/onise/missing"), default),
            "repository.unreachable", "a repository the host does not answer for says so");

        var made = await draft.Handle(new DraftFromRepositoryCommand(owner, portfolioId, "https://github.com/onise/ledger-service.git"), default);
        Check.Ok(made, "a repository the host answers for becomes a draft");
        var d = made.Value;
        Check.True(d.Title == "Ledger Service" && d.Slug == "ledger-service", $"the name is the title, humanised, and the slug ({d.Title} / {d.Slug})");
        Check.True(d.Summary == "Double-entry bookkeeping as a service.", $"the host's description is the summary ({d.Summary})");
        Check.True(d.Technologies.SequenceEqual(new[] { "C#", "TypeScript", "Dockerfile" }),
            $"the languages are the stack, most code first ({string.Join(", ", d.Technologies)})");
        Check.True(d.Body!.StartsWith("# Ledger", StringComparison.Ordinal) && d.LiveUrl == "https://ledger.example.com"
                   && d.Stars == 42 && d.RepositoryUrl == "https://github.com/onise/ledger-service.git",
            "the README is the body, the homepage the live link, the stars travel");
        Check.True(d.Start == new DateOnly(2026, 5, 2) && d.Warnings.Any(x => x.Contains("start date", StringComparison.Ordinal)),
            $"the start date is the last push, and the draft says that is a guess ({d.Start})");

        var readmeOnly = DraftFromRepositoryHandler.Draft(
            new RepositorySnapshot("tiny_tool", null,
                "[![build](https://x/badge.svg)](https://x)\n\n# Tiny Tool\n\nA **small** command line tool that renames [files](https://x) by their dates.\n\n## Usage\n\n...",
                null, new Dictionary<string, long>(), Array.Empty<string>(), 0, 0, null),
            WebUrl.Create("https://github.com/onise/tiny_tool").Value, w.Clock.UtcNow);
        Check.True(readmeOnly.Summary == "A small command line tool that renames files by their dates.",
            $"without a description the README's first prose paragraph is the summary, badges and headings skipped, markup stripped ({readmeOnly.Summary})");
        Check.True(readmeOnly.Title == "Tiny Tool" && readmeOnly.Slug == "tiny-tool" && readmeOnly.Warnings.Count >= 2,
            "an underscore name reads as words, and the missing languages are warned about");

        var bare = DraftFromRepositoryHandler.Draft(
            new RepositorySnapshot("x", null, null, null, new Dictionary<string, long>(), Array.Empty<string>(), 0, 0, null),
            WebUrl.Create("https://github.com/onise/x").Value, w.Clock.UtcNow);
        Check.True(bare.Summary.Length > 0 && bare.Body is null && bare.Slug.Length >= Slug.MinLength,
            "a repository with nothing in it still drafts something the rules will accept");

        Check.Section("Repository draft / the owner's yes creates the piece through the ordinary commands");

        var confirm = new ConfirmRepositoryDraftHandler(w.Portfolios, w.Technologies,
            new CreateWorkItemHandler(w.Portfolios, w.Work, w.Uow),
            new SetWorkItemFacetHandler(w.Work, w.Portfolios, w.Uow),
            new ReplaceWorkItemBlocksHandler(w.Work, w.Portfolios, w.Uow),
            w.Uow);
        var discipline = Guid.NewGuid();
        var before = w.Technologies.Items.Count;

        Check.Fails(await confirm.Handle(new ConfirmRepositoryDraftCommand(Guid.NewGuid(), portfolioId, d, new[] { discipline }), default),
            "portfolio.forbidden", "a stranger cannot confirm");
        Check.True(w.Technologies.Items.Count == before, "and their attempt added nothing to the shared taxonomy");

        var created = await confirm.Handle(new ConfirmRepositoryDraftCommand(owner, portfolioId, d, new[] { discipline }), default);
        Check.Ok(created, "the owner confirms");
        var item = w.Work.Items[new WorkItemId(created.Value.WorkItemId)];
        Check.True(item.Title == "Ledger Service" && item.Slug.Value == "ledger-service" && item.State == PublicationState.Draft,
            "the piece exists, as a draft");
        var code = item.Facets.OfType<CodeFacet>().Single();
        Check.True(code.Repository?.Value == "https://github.com/onise/ledger-service.git" && code.Live?.Value == "https://ledger.example.com"
                   && code.TechStack.Count == 3,
            $"with a code facet: the repository, the live link, three technologies ({code.TechStack.Count})");
        Check.True(created.Value.TechnologiesCreated == w.Technologies.Items.Count - before && created.Value.Technologies == 3,
            $"the technologies the taxonomy lacked were made, the rest found by name (made {created.Value.TechnologiesCreated}, count {w.Technologies.Items.Count - before}, stack {created.Value.Technologies})");
        Check.True(item.Blocks.Count == 1 && item.Blocks[0] is RichTextBlock && created.Value.Blocks == 1,
            "and the README is its first block");

        Check.Fails(await confirm.Handle(new ConfirmRepositoryDraftCommand(owner, portfolioId, d, new[] { discipline }), default),
            "work.slug_taken", "confirming the same draft twice is the ordinary slug refusal, and nothing half-made is left");
        Check.Fails(await confirm.Handle(new ConfirmRepositoryDraftCommand(owner, portfolioId, d with { Slug = "ledger-two", Technologies = new[] { new string('x', 80) } }, new[] { discipline }), default),
            "taxonomy.name", "a technology name the taxonomy refuses stops everything before a piece exists");
        Check.True(!w.Work.Items.Values.Any(i => i.Slug.Value == "ledger-two"), "which is what \"before\" means");
    }

    private sealed class ScriptedReader : IRepositoryReader
    {
        public bool Supports(WebUrl repository) => repository.Value.Contains("github.com", StringComparison.OrdinalIgnoreCase);

        public Task<RepositorySnapshot?> Read(WebUrl repository, CancellationToken ct) =>
            Task.FromResult(repository.Value.Contains("ledger-service", StringComparison.Ordinal)
                ? new RepositorySnapshot("ledger-service", "Double-entry bookkeeping as a service.",
                    "# Ledger\n\nDouble-entry bookkeeping as a service.\n", "https://ledger.example.com",
                    new Dictionary<string, long> { ["TypeScript"] = 2_000, ["C#"] = 9_000, ["Dockerfile"] = 100 },
                    new[] { "accounting" }, 42, 3, new DateTimeOffset(2026, 5, 2, 10, 0, 0, TimeSpan.Zero))
                : null);
    }
}
