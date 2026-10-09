using Folio.Application.Contracts;
using Folio.Application.Portfolios;
using Folio.Domain.Common;
using Folio.Domain.Portfolios;
using Folio.TestKit;

namespace Folio.Application.Tests;

/// <summary>
/// The faces a band is shown on, through the sections route: named by the face's slug, refused
/// when the portfolio has no such face, read back to the editor, and kept by a payload that leaves
/// them out - the way a lens or a layout is kept by a reorder.
/// </summary>
public static class SectionFacesUseCaseTests
{
    public static async Task Run()
    {
        var w = new TestWorld();
        var owner = Some.User().WithEmail("faces-owner@example.com").Build();
        w.Users.Items[owner.Id] = owner;
        var portfolio = Some.Portfolio().OwnedBy(owner.Id).At("faces").Build();
        w.Portfolios.Items[portfolio.Id] = portfolio;
        portfolio.ReplaceProfessions(new[]
        {
            Profession.Create(Slug.Create("fullstack").Value, "Fullstack developer", null, new[] { DisciplineId.New() }, true).Value,
            Profession.Create(Slug.Create("ai-filmmaker").Value, "AI filmmaker", null, new[] { DisciplineId.New() }, false).Value,
        }, w.Clock);

        Check.Section("Sections / a band on some of the faces");

        var sections = new ReplacePortfolioSectionsHandler(w.Portfolios, w.Uow, w.Versions, w.Preconditions, w.Clock);
        Check.Fails(await sections.Handle(new ReplacePortfolioSectionsCommand(owner.Id.Value, portfolio.Id.Value, new[]
        {
            new SectionDto("Work", "work", 0, true, null, Faces: new[] { "astronaut" })
        }), default), "portfolio.section_face", "a face the portfolio does not have is refused");
        Check.Fails(await sections.Handle(new ReplacePortfolioSectionsCommand(owner.Id.Value, portfolio.Id.Value, new[]
        {
            new SectionDto("Work", "work", 0, true, null, Faces: new[] { "Not a slug!" })
        }), default), "portfolio.section_face", "and so is a word that cannot be a face's slug");

        Check.Ok(await sections.Handle(new ReplacePortfolioSectionsCommand(owner.Id.Value, portfolio.Id.Value, new[]
        {
            new SectionDto("Work", "work", 0, true, null, Faces: Array.Empty<string>()),
            new SectionDto("Work", "film", 1, true, "Film", Faces: new[] { "ai-filmmaker" })
        }), default), "a Film band on the filmmaker's face, the work on every face");

        async Task<IReadOnlyList<SectionDto>> Read() =>
            (await new GetPortfolioByIdHandler(w.Portfolios, w.Technologies)
                .Handle(new GetPortfolioByIdQuery(owner.Id.Value, portfolio.Id.Value), default)).Value.Content.Sections;

        var read = await Read();
        Check.True(read.Single(s => s.Key == "film").Faces is ["ai-filmmaker"] && read.Single(s => s.Key == "work").Faces is { Count: 0 },
            "the editor reads back which faces each band is on");

        Check.Ok(await sections.Handle(new ReplacePortfolioSectionsCommand(owner.Id.Value, portfolio.Id.Value, new[]
        {
            new SectionDto("Work", "film", 0, true, "Film"),
            new SectionDto("Work", "work", 1, true, null)
        }), default), "a reorder that says nothing of faces");
        Check.True((await Read()).Single(s => s.Key == "film").Faces is ["ai-filmmaker"],
            "keeps the faces it did not mention");
    }
}
