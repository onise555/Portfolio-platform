using Folio.Application.Contracts;
using Folio.Application.Cv;
using Folio.Domain.Common;
using Folio.TestKit;

namespace Folio.Application.Tests;

/// <summary>
/// The owner shaping each lens's CV, and the CV reading what was shaped. Runs right after the
/// presentation suite, which proved the unshaped CV; it leaves the lens back at the default so
/// every suite after it reads the CV it expects.
/// </summary>
public static class CvSettingsUseCaseTests
{
    public static async Task Run(TestWorld w, Guid owner, Guid portfolioId, Guid projectId)
    {
        Check.Section("CV settings per lens");

        var slug = w.Portfolios.Items[new PortfolioId(portfolioId)].Slug.Value;

        var read = new GetCvSettingsHandler(w.Portfolios);
        var settings = await read.Handle(new GetCvSettingsQuery(owner, portfolioId), default);
        Check.True(!settings.IsFailure && settings.Value.Lenses.Count == 3,
            "the owner reads every lens, shaped or default, so the screen has no empty tab");
        Check.True(settings.Value.Lenses.All(l => l.Headline is null && l.Sections.Count == 8
                && l.Sections.All(s => s.Visible) && l.Projects.Count == 0 && !l.AttachPdfToFirstAnswer),
            "an unshaped lens reads as the default: no headline, every part on, no pick");
        Check.Fails(await read.Handle(new GetCvSettingsQuery(Guid.NewGuid(), portfolioId), default),
            "portfolio.forbidden", "another user cannot read the CV settings");

        var update = new UpdateCvSettingsHandler(w.Portfolios, w.Work, w.Uow, w.Versions, w.Preconditions, w.Clock);
        Check.Fails(await update.Handle(new UpdateCvSettingsCommand(owner, portfolioId, "Astronaut", null, null, null, false), default),
            "cv.lens", "unknown lens rejected");
        Check.Fails(await update.Handle(new UpdateCvSettingsCommand(owner, portfolioId, "Client", null,
                new[] { new CvSectionSettingDto("Hobbies", true) }, null, false), default),
            "cv.section", "unknown section rejected");
        Check.Fails(await update.Handle(new UpdateCvSettingsCommand(owner, portfolioId, "Client", null,
                new[] { new CvSectionSettingDto("Summary", true) }, null, false), default),
            "cv.sections", "a list that drops a part rejected: a part with no switch cannot be found again");
        Check.Fails(await update.Handle(new UpdateCvSettingsCommand(owner, portfolioId, "Client",
                new string('h', 121), null, null, false), default),
            "cv.headline", "overlong headline rejected");
        Check.Fails(await update.Handle(new UpdateCvSettingsCommand(owner, portfolioId, "Client", null, null,
                new[] { projectId, projectId }, false), default),
            "cv.projects_duplicate", "the same piece twice rejected");
        Check.Fails(await update.Handle(new UpdateCvSettingsCommand(owner, portfolioId, "Client", null, null,
                new[] { Guid.NewGuid() }, false), default),
            "cv.projects_unknown", "a piece this portfolio does not own rejected - never a blank where a project was promised");
        Check.Fails(await update.Handle(new UpdateCvSettingsCommand(Guid.NewGuid(), portfolioId, "Client", null, null, null, false), default),
            "portfolio.forbidden", "another user cannot shape the CV");

        var sections = new[] { "Projects", "Summary", "Experience", "Skills", "Education", "Certificates", "Languages", "Awards" }
            .Select(s => new CvSectionSettingDto(s, s != "Languages")).ToList();
        Check.Ok(await update.Handle(new UpdateCvSettingsCommand(owner, portfolioId, "Client",
                "  Builds products for clients  ", sections, new[] { projectId }, true), default),
            "the client lens is shaped: a headline, projects first, languages off, one piece put forward, the PDF on the first answer");

        settings = await read.Handle(new GetCvSettingsQuery(owner, portfolioId), default);
        var client = settings.Value.Lenses.Single(l => l.Lens == "Client");
        Check.True(client.Headline == "Builds products for clients" && client.AttachPdfToFirstAnswer
                && client.Sections[0].Section == "Projects"
                && !client.Sections.Single(s => s.Section == "Languages").Visible
                && client.Projects.SequenceEqual(new[] { projectId }),
            "the shape is read back as written, headline trimmed");
        Check.True(settings.Value.Lenses.Single(l => l.Lens == "Recruiter").Headline is null
                && settings.Value.Lenses.Single(l => l.Lens == "Engineer").Headline is null,
            "the other lenses are untouched");

        var cv = new GetCvHandler(w.Portfolios, w.Work, w.Technologies, w.Disciplines);
        var shaped = await cv.Handle(new GetCvQuery(slug, "Client"), default);
        Check.True(!shaped.IsFailure && shaped.Value.Headline == "Builds products for clients",
            "the client CV carries the lens's headline instead of the profile's");
        Check.True(shaped.Value.Sections![0] == "Projects" && !shaped.Value.Sections.Contains("Languages")
                && shaped.Value.Sections.Count == 7,
            "the CV prints the parts in the owner's order and leaves the switched-off part out");
        Check.True(shaped.Value.Languages.Count == 0, "the switched-off part is empty on the CV, not merely unlisted");
        Check.True(shaped.Value.Projects.Count == 1, "the CV shows the piece put forward and nothing else");
        Check.True(shaped.Value.Awards is not null, "the CV answers the awards line even when no piece has one");

        var untouched = await cv.Handle(new GetCvQuery(slug, "Recruiter"), default);
        Check.True(!untouched.IsFailure && untouched.Value.Headline != "Builds products for clients"
                && untouched.Value.Sections!.Count == 8 && untouched.Value.Sections[0] == "Summary",
            "a lens the owner did not shape prints everything in the default order");

        Check.Ok(await update.Handle(new UpdateCvSettingsCommand(owner, portfolioId, "Client", null, null, null, false), default),
            "the lens goes back to the default");
        var restored = await cv.Handle(new GetCvQuery(slug, "Client"), default);
        Check.True(!restored.IsFailure && restored.Value.Sections!.Count == 8 && restored.Value.Languages.Count > 0,
            "and the CV prints everything again");
    }
}
