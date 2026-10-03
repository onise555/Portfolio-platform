using Folio.Application.Abstractions;
using Folio.Application.Contracts;
using Folio.Application.Cv;
using Folio.Application.Portfolios;
using Folio.Domain.Common;
using Folio.Domain.Taxonomy;
using Folio.TestKit;

namespace Folio.Application.Tests;

/// <summary>SPEC §3.5: a CV in, a draft out, and the owner's yes writes it through the profile's own commands.</summary>
public static class CvImportUseCaseTests
{
    public static async Task Run(TestWorld w, Guid owner, Guid portfolioId)
    {
        Check.Section("CV import / read by rule, from headings and dates");

        var text = string.Join("\n", MinimalPdf.SampleCv);
        var draft = CvTextReader.Read(text);

        Check.True(draft.FullName == "Nino Beridze" && draft.Headline == "Backend Engineer and Technical Writer",
            $"the name and the headline are the first two lines ({draft.FullName} / {draft.Headline})");
        Check.True(draft.Location == "Tbilisi, Georgia", $"a city, country line is the location ({draft.Location})");
        Check.True(draft.Bio?.StartsWith("Eight years", StringComparison.Ordinal) == true, "the summary section is the bio");
        Check.True(draft.Experience.Count == 2, $"two experience entries, one per date range ({draft.Experience.Count})");
        var first = draft.Experience[0];
        Check.True(first.Role == "Senior Backend Engineer" && first.Company == "Harbour Systems"
                   && first.Start == new DateOnly(2021, 3, 1) && first.End is null,
            $"\"Role - Company\" above \"Mar 2021 - Present\" reads as role, company, month, open end ({first.Role} / {first.Company} / {first.Start})");
        Check.True(first.Highlights.Count == 2 && first.Highlights[0].StartsWith("Led", StringComparison.Ordinal),
            "the bullets under it are highlights, stripped of their bullets");
        var second = draft.Experience[1];
        Check.True(second.Role == "Backend Engineer" && second.Company == "Ledger Co" && second.Start.Year == 2018 && second.End == new DateOnly(2021, 1, 1)
                   && second.Summary == "Built the reconciliation pipeline.",
            $"\"Role at Company\" with bare years and a sentence reads too ({second.Role} / {second.Company} / {second.Summary})");
        Check.True(draft.Education.Count == 1 && draft.Education[0].Institution == "Tbilisi State University"
                   && draft.Education[0].Program == "BSc Computer Science",
            $"education puts the university where the institution goes whichever side of the dash it was ({draft.Education.FirstOrDefault()?.Institution})");
        Check.True(draft.Skills.Count == 8 && draft.Skills[0].Name == "C#" && draft.Skills[0].Tier == "Primary" && draft.Skills[7].Name == "Mentoring",
            $"skills split on commas across lines, the first eight primary ({draft.Skills.Count})");
        Check.True(draft.ReadBy == "text" && draft.Warnings.Count == 0, "read by rule, with nothing to warn about");

        var sparse = CvTextReader.Read("Just a paragraph with no headings and 2020 somewhere.");
        Check.True(sparse.Experience.Count == 0 && sparse.Warnings.Count >= 2,
            $"a document with no sections warns rather than invents ({sparse.Warnings.Count} warnings)");

        Check.Section("CV import / the use case, with the model absent and present");

        var extractor = new ScriptedExtractor { Text = text };
        var parser = new ScriptedParser();
        var import = new ImportCvHandler(w.Portfolios, extractor, parser);

        Check.Fails(await import.Handle(new ImportCvCommand(Guid.NewGuid(), portfolioId, Stream.Null), default),
            "portfolio.forbidden", "a stranger cannot import into somebody's profile");

        var byRule = await import.Handle(new ImportCvCommand(owner, portfolioId, Stream.Null), default);
        Check.True(byRule.IsSuccess && byRule.Value.ReadBy == "text" && byRule.Value.Experience.Count == 2,
            "without a model the rules read it");

        parser.Available = true;
        parser.Answer = new CvImportDraftDto("Nino B.", "Engineer", null, null,
            Array.Empty<ExperienceDto>(), Array.Empty<EducationDto>(), new[] { new CvSkillDraftDto("Rust") }, "model", Array.Empty<string>());
        var byModel = await import.Handle(new ImportCvCommand(owner, portfolioId, Stream.Null), default);
        Check.True(byModel.IsSuccess && byModel.Value.ReadBy == "model" && byModel.Value.FullName == "Nino B.",
            "with one, the model's reading is the draft");
        parser.Answer = null;
        var fallback = await import.Handle(new ImportCvCommand(owner, portfolioId, Stream.Null), default);
        Check.True(fallback.IsSuccess && fallback.Value.ReadBy == "text", "and when the model cannot answer, the rules do");

        extractor.Text = null;
        Check.Fails(await import.Handle(new ImportCvCommand(owner, portfolioId, Stream.Null), default),
            "cv.unreadable", "a file that is not a PDF is refused by name");
        extractor.Text = "   ";
        Check.Fails(await import.Handle(new ImportCvCommand(owner, portfolioId, Stream.Null), default),
            "cv.no_text", "and a PDF of pictures says what to do instead");

        Check.Section("CV import / the owner's yes writes it through the profile's own commands");

        var confirm = new ConfirmCvImportHandler(w.Portfolios, w.Technologies,
            new UpdatePortfolioProfileHandler(w.Portfolios, w.Uow, w.Versions, w.Preconditions, w.Clock),
            new ReplacePortfolioExperienceHandler(w.Portfolios, w.Uow, w.Versions, w.Preconditions, w.Clock),
            new ReplacePortfolioEducationHandler(w.Portfolios, w.Uow, w.Versions, w.Preconditions, w.Clock),
            new ReplacePortfolioSkillsHandler(w.Portfolios, w.Uow, w.Versions, w.Preconditions, w.Clock),
            w.Uow);

        // An earlier suite may already have made C#; whichever it is, the import must find it by name.
        var csharp = w.Technologies.Items.Values.FirstOrDefault(t => t.Name == "C#");
        if (csharp is null)
        {
            csharp = Technology.Create("C#", "csharp", TechCategory.Language).Value;
            w.Technologies.Items[csharp.Id] = csharp;
        }
        var technologiesBefore = w.Technologies.Items.Count;

        Check.Fails(await confirm.Handle(new ConfirmCvImportCommand(Guid.NewGuid(), portfolioId, draft), default),
            "portfolio.forbidden", "a stranger cannot confirm");
        Check.Fails(await confirm.Handle(new ConfirmCvImportCommand(owner, portfolioId, draft, false, false, false, false), default),
            "cv.nothing_to_import", "nothing selected is nothing written");

        var written = await confirm.Handle(new ConfirmCvImportCommand(owner, portfolioId, draft), default);
        Check.Ok(written, "the owner confirms the draft");
        var portfolio = w.Portfolios.Items[new PortfolioId(portfolioId)];
        Check.True(written.Value.Experience == 2 && portfolio.Experience.Count == 2 && portfolio.Experience[0].Company == "Harbour Systems",
            "the experience is the draft's");
        Check.True(written.Value.Education == 1 && portfolio.Education.Count == 1, "and the education");
        Check.True(portfolio.Profile.FullName == "Nino Beridze" && portfolio.Profile.Location == "Tbilisi, Georgia",
            "the profile took the name and the location");
        Check.True(written.Value.Skills == 8 && portfolio.Skills.Count == 8, $"eight skills ({portfolio.Skills.Count})");
        Check.True(written.Value.TechnologiesCreated == 7 && w.Technologies.Items.Count == technologiesBefore + 7,
            $"seven technologies were created for the names the taxonomy lacked, and C# was found by name ({written.Value.TechnologiesCreated})");
        Check.True(portfolio.Skills.Any(s => s.Technology == csharp.Id), "the existing C# is the one the skill points at");
        Check.True(w.Technologies.Items.Values.Any(t => t.Slug.Value == "go-tech") && w.Technologies.Items.Values.Any(t => t.Slug.Value == "postgresql"),
            "with slugs from their names");

        var badDates = draft with { Experience = new[] { draft.Experience[0] with { Start = new DateOnly(2030, 1, 1), End = new DateOnly(2020, 1, 1) } } };
        Check.Fails(await confirm.Handle(new ConfirmCvImportCommand(owner, portfolioId, badDates, Profile: false, Education: false, Skills: false), default),
            "range.end_before_start", "a corrected draft that breaks a rule is refused with the rule's own code");

        Check.True(ConfirmCvImportHandler.SlugFor("C++", Array.Empty<Technology>()) == "cpp"
                   && ConfirmCvImportHandler.SlugFor("Node.js", Array.Empty<Technology>()) == "node-js"
                   && ConfirmCvImportHandler.SlugFor("Go", new[] { Technology.Create("Go", "go-tech", TechCategory.Language).Value }) == "go-tech-2",
            "slugs are latin, and a taken one gets a number");
    }

    private sealed class ScriptedExtractor : IDocumentTextExtractor
    {
        public string? Text { get; set; }
        public Task<string?> ExtractText(Stream document, CancellationToken ct) => Task.FromResult(Text);
    }

    private sealed class ScriptedParser : ICvParser
    {
        public bool Available { get; set; }
        public CvImportDraftDto? Answer { get; set; }
        public bool IsAvailable => Available;
        public Task<CvImportDraftDto?> Parse(string text, CancellationToken ct) => Task.FromResult(Answer);
    }
}
