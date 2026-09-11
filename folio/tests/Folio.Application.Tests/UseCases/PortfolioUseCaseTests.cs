using Folio.Application.Contracts;
using Folio.Application.Portfolios;
using Folio.Application.Taxonomy;
using Folio.Application.Users;
using Folio.TestKit;

namespace Folio.Application.Tests;

public static class PortfolioUseCaseTests
{
    public static async Task<(Guid Owner, Guid Portfolio)> Run(TestWorld w)
    {
        Check.Section("Users & portfolio");

        var register = new RegisterUserHandler(w.Users, w.Hasher, w.Uow, w.Clock);
        var owner = await register.Handle(
            new RegisterUserCommand(null, "onise@example.com", "Onise", "Owner", "correct-horse-battery"), default);
        Check.Ok(owner, "the first account bootstraps without a caller");

        // From here registration is closed: this is the difference between a portfolio and a
        // sign-up form that hands the site to a stranger.
        Check.Fails(await register.Handle(
                new RegisterUserCommand(null, "intruder@example.com", "Intruder", "Owner", "correct-horse-battery"), default),
            "auth.required", "anonymous registration refused once an account exists");
        Check.Fails(await register.Handle(
                new RegisterUserCommand(Guid.NewGuid(), "intruder@example.com", "Intruder", "Owner", "correct-horse-battery"), default),
            "user.forbidden", "an unknown actor cannot create accounts");
        Check.Fails(await register.Handle(
                new RegisterUserCommand(owner.Value, "onise@example.com", "Imposter", "Owner", "correct-horse-battery"), default),
            "user.email_taken", "duplicate email rejected");
        Check.Fails(await register.Handle(
                new RegisterUserCommand(owner.Value, "x@example.com", "X", "Wizard", "correct-horse-battery"), default),
            "user.role", "unknown role rejected");

        var create = new CreatePortfolioHandler(w.Portfolios, w.Uow);
        var pf = await create.Handle(
            new CreatePortfolioCommand(owner.Value, "onise", "Onise", "Fullstack Developer", "onise@example.com"),
            default);
        Check.Ok(pf, "portfolio created");
        Check.Fails(await create.Handle(
                new CreatePortfolioCommand(Guid.NewGuid(), "onise", "Other", "Dev", "o2@example.com"), default),
            "portfolio.slug_taken", "duplicate slug rejected");

        var stranger = Guid.NewGuid();
        var profile = new UpdatePortfolioProfileHandler(w.Portfolios, w.Uow, w.Versions, w.Preconditions, w.Clock);
        Check.Fails(await profile.Handle(new UpdatePortfolioProfileCommand(
                stranger, pf.Value, "X", "Y", null, null, null, "OpenToWork", null), default),
            "portfolio.forbidden", "non-owner update rejected");
        Check.Ok(await profile.Handle(new UpdatePortfolioProfileCommand(
                owner.Value, pf.Value, "Onise", "Fullstack .NET / Angular Developer", "Bio.",
                null, "Tbilisi, Georgia", "OpenToBoth", "Open to offers"), default),
            "owner updated the profile");

        Check.Section("About me");

        var contact = new UpdatePortfolioContactHandler(w.Portfolios, w.Uow, w.Versions, w.Preconditions, w.Clock);
        Check.Ok(await contact.Handle(new UpdatePortfolioContactCommand(
                owner.Value, pf.Value, "onise@example.com", "+995555123456", "https://cal.com/onise",
                new[] { new SocialLinkDto("GitHub", null, "https://github.com/onise") }), default),
            "contact with phone, booking and socials saved");
        Check.Fails(await contact.Handle(new UpdatePortfolioContactCommand(
                owner.Value, pf.Value, "onise@example.com", "abc", null, Array.Empty<SocialLinkDto>()), default),
            "phone.invalid", "invalid phone rejected through the mapper");

        var experience = new ReplacePortfolioExperienceHandler(w.Portfolios, w.Uow, w.Versions, w.Preconditions, w.Clock);
        Check.Ok(await experience.Handle(new ReplacePortfolioExperienceCommand(owner.Value, pf.Value, new[]
        {
            new ExperienceDto("Freelance Fullstack Developer", "Upwork", new DateOnly(2025, 1, 1), null,
                "Freelance", "Delivery for international clients.",
                new[] { "Chrome extension with 392 tests" }, null)
        }), default), "experience replaced");

        var education = new ReplacePortfolioEducationHandler(w.Portfolios, w.Uow, w.Versions, w.Preconditions, w.Clock);
        Check.Ok(await education.Handle(new ReplacePortfolioEducationCommand(owner.Value, pf.Value, new[]
        {
            new EducationDto("IT Academy Step Georgia", "Fullstack Development",
                new DateOnly(2024, 1, 1), new DateOnly(2025, 1, 1), null)
        }), default), "education replaced");

        var certificates = new ReplacePortfolioCertificatesHandler(w.Portfolios, w.Uow, w.Versions, w.Preconditions, w.Clock);
        Check.Ok(await certificates.Handle(new ReplacePortfolioCertificatesCommand(owner.Value, pf.Value, new[]
        {
            new CertificateDto("Fullstack Development", "IT Academy Step", new DateOnly(2025, 1, 15), null, null)
        }), default), "certificates replaced");

        var languages = new ReplacePortfolioLanguagesHandler(w.Portfolios, w.Uow, w.Versions, w.Preconditions, w.Clock);
        Check.Ok(await languages.Handle(new ReplacePortfolioLanguagesCommand(owner.Value, pf.Value, new[]
        {
            new LanguageDto("Georgian", "Native"), new LanguageDto("English", "Professional")
        }), default), "languages replaced");
        Check.Fails(await languages.Handle(new ReplacePortfolioLanguagesCommand(owner.Value, pf.Value, new[]
        {
            new LanguageDto("Georgian", "Perfect")
        }), default), "language.proficiency", "unknown proficiency rejected");

        var createTech = new CreateTechnologyHandler(w.Technologies, w.Users, w.Uow);
        var csharp = await createTech.Handle(new CreateTechnologyCommand(owner.Value, "C#", "csharp", "Language"), default);
        Check.Ok(csharp, "technology created");
        Check.Fails(await createTech.Handle(new CreateTechnologyCommand(owner.Value, "C#", "csharp", "Language"), default),
            "taxonomy.name_taken", "duplicate technology name rejected");

        var skills = new ReplacePortfolioSkillsHandler(w.Portfolios, w.Uow, w.Versions, w.Preconditions, w.Clock);
        Check.Ok(await skills.Handle(new ReplacePortfolioSkillsCommand(owner.Value, pf.Value, new[]
        {
            new SkillDto(csharp.Value, null, "Primary", "Advanced", "3 projects",
                Evidence: new[] { Guid.NewGuid() })
        }), default), "skills replaced");

        // BUILD-PLAN M13, over the wire rather than in the domain: the same claim without work
        // behind it is refused before it reaches the aggregate.
        Check.Fails(await skills.Handle(new ReplacePortfolioSkillsCommand(owner.Value, pf.Value, new[]
        {
            new SkillDto(csharp.Value, null, "Primary", "Advanced", "3 projects")
        }), default), "skill.evidence_required", "and Advanced with no evidence is refused here too");

        Check.Section("Publication lifecycle");

        var query = new GetPublicPortfolioHandler(w.Portfolios, w.Technologies, w.Redirects, w.Media, w.Work);
        Check.Fails(await query.Handle(new GetPublicPortfolioQuery("onise"), default),
            "portfolio.not_found", "draft is invisible publicly");

        var publish = new PublishPortfolioHandler(w.Portfolios, w.Uow, w.Versions, w.Preconditions, w.Clock);
        Check.Ok(await publish.Handle(new PublishPortfolioCommand(owner.Value, pf.Value), default),
            "portfolio published");

        var view = await query.Handle(new GetPublicPortfolioQuery("onise"), default);
        Check.Ok(view, "published portfolio visible");
        var page = view.Value.Portfolio!;
        Check.True(page.Experience.Count == 1 && page.Languages.Count == 2 && page.Certificates.Count == 1,
            "the about-me data reaches the public read model");
        Check.True(page.Skills.Count == 1 && page.Skills[0].TechnologyName == "C#",
            "skill ids are resolved to technology names");

        var unpublish = new UnpublishPortfolioHandler(w.Portfolios, w.Uow, w.Versions, w.Preconditions, w.Clock);
        Check.Ok(await unpublish.Handle(new UnpublishPortfolioCommand(owner.Value, pf.Value), default),
            "portfolio unpublished");
        Check.Fails(await query.Handle(new GetPublicPortfolioQuery("onise"), default),
            "portfolio.not_found", "unpublishing hides it again");
        await publish.Handle(new PublishPortfolioCommand(owner.Value, pf.Value), default);

        var slug = new ChangePortfolioSlugHandler(w.Portfolios, w.Uow, w.Clock);
        Check.Ok(await slug.Handle(new ChangePortfolioSlugCommand(owner.Value, pf.Value, "onise-dev"), default),
            "slug changed");
        Check.Ok(await query.Handle(new GetPublicPortfolioQuery("onise-dev"), default),
            "portfolio reachable under the new slug");

        // The rename knowledge now lives in the query, so the old address answers "moved"
        // rather than "gone" — and the endpoint only has to turn that into a 301.
        w.Redirects.Portfolios["onise"] = "onise-dev";
        var moved = await query.Handle(new GetPublicPortfolioQuery("onise"), default);
        Check.Ok(moved, "an old slug still resolves");
        Check.True(moved.Value.Portfolio is null && moved.Value.MovedToSlug == "onise-dev",
            "and reports where it moved to instead of returning the page");

        var list = new ListPortfoliosHandler(w.Portfolios);
        var listed = await list.Handle(new ListPortfoliosQuery(owner.Value), default);
        Check.True(listed.Value.Count == 1, "owner sees exactly their own portfolios");
        var strangerList = await list.Handle(new ListPortfoliosQuery(stranger), default);
        Check.True(strangerList.Value.Count == 0, "a stranger sees none");

        return (owner.Value, pf.Value);
    }
}
