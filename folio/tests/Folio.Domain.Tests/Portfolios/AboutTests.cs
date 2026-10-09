using Folio.Domain.Common;
using Folio.Domain.Portfolios;
using Folio.TestKit;

namespace Folio.Domain.Tests;

public static class AboutTests
{
    public static void Run()
    {
        Check.Section("About me / profile & contact");

        var clock = new FixedClock();

        Check.Ok(PhoneNumber.Create("+995 555 12-34-56"), "phone with spaces/dashes normalizes");
        Check.Fails(PhoneNumber.Create("12ab34"), "phone.invalid", "alphanumeric phone rejected");

        Check.Fails(Profile.Create("Onise", location: new string('x', 81)),
            "profile.location", "over-long location rejected");
        var profile = Profile.Create("Onise", "Fullstack .NET / Angular Developer",
            location: "Tbilisi, Georgia",
            availability: AvailabilityStatus.OpenToBoth, availabilityNote: "Open to full-time and freelance").Value;
        Check.True(profile.Availability == AvailabilityStatus.OpenToBoth, "availability stored");

        var gh = SocialLink.Create(SocialKind.GitHub, WebUrl.Create("https://github.com/onise").Value).Value;
        Check.True(gh.Label == "GitHub", "social label defaults from kind");

        Check.Section("About me / entries");

        Check.Fails(CertificateEntry.Create("  ", "IT Academy Step", new DateOnly(2025, 1, 15)),
            "certificate.fields", "blank certificate title rejected");
        var cert = CertificateEntry.Create("Fullstack Development", "IT Academy Step Georgia",
            new DateOnly(2025, 1, 15)).Value;

        Check.Fails(LanguageSkill.Create(" ", LanguageProficiency.Native), "language.name", "blank language rejected");
        var ka = LanguageSkill.Create("Georgian", LanguageProficiency.Native).Value;
        var kaDup = LanguageSkill.Create("georgian", LanguageProficiency.Basic).Value;
        var en = LanguageSkill.Create("English", LanguageProficiency.Professional).Value;

        var portfolio = Portfolio.Create(
            UserId.New(), Slug.Create("onise-about").Value, profile,
            ContactInfo.Create(EmailAddress.Create("onise@example.com").Value,
                new[] { gh },
                PhoneNumber.Create("+995555123456").Value,
                WebUrl.Create("https://cal.com/onise").Value).Value).Value;

        Check.Fails(portfolio.ReplaceLanguages(new[] { ka, kaDup }, clock),
            "portfolio.languages_duplicate", "case-insensitive duplicate language rejected");
        Check.Ok(portfolio.ReplaceLanguages(new[] { ka, en }, clock), "languages replaced");
        Check.Ok(portfolio.ReplaceCertificates(new[] { cert }, clock), "certificates replaced");

        Check.Section("About me / in another language");
        Check.Fails(ProfileTranslation.Create("fr", "x", null, null), "translation.language",
            "a language the platform does not write in is refused");
        Check.Fails(portfolio.SetProfileTranslation(ProfileTranslation.Create("en", "Backend engineer", null, null).Value, clock),
            "translation.primary", "the portfolio's own language is not a translation");
        Check.Fails(ProfileTranslation.Create("ka", null, null, null), "translation.empty", "an empty translation is refused");
        Check.True(ProfileTranslation.Create("ka", null, null, null, location: "  თბილისი, საქართველო ").Value.Location == "თბილისი, საქართველო",
            "the place alone is a translation: a Georgian page says თბილისი, trimmed");
        Check.Fails(ProfileTranslation.Create("ka", null, null, null, location: new string('თ', 81)),
            "profile.location", "a place longer than the profile's own is refused");
        Check.Fails(ProfileTranslation.Create("ka", null, null, null, new Dictionary<string, string> { ["about"] = "" }),
            "translation.section_title", "a blank section title is refused");
        var kaProfile = ProfileTranslation.Create("ka", "  ბექენდ ინჟინერი  ", null, "ღიაა შემოთავაზებებისთვის",
            new Dictionary<string, string> { ["about"] = "ჩემ შესახებ" }).Value;
        Check.Ok(portfolio.SetProfileTranslation(kaProfile, clock), "a Georgian profile is attached");
        var text = portfolio.ProfileIn("ka");
        Check.True(text is { Headline: "ბექენდ ინჟინერი", Language: "ka" } && text.Bio == portfolio.Profile.Bio,
            "asked for in Georgian: the translated headline, the original bio where none was given, and the language served");
        Check.True(portfolio.ProfileIn(null).Language == portfolio.DefaultLocale && portfolio.ProfileIn("fr").Headline == portfolio.Profile.Headline,
            "unasked or unknown, the profile is its own");
        var about = portfolio.Sections.First(s => s.Kind == SectionKind.About);
        Check.True(portfolio.SectionTitleIn(about, "ka") == "ჩემ შესახებ" && portfolio.SectionTitleIn(about, null) == about.CustomTitle,
            "a section's title follows the language, and falls back to the owner's own title");
        Check.True(portfolio.TranslationLanguages.SequenceEqual(new[] { "ka" }), "the portfolio knows which languages it exists in");
        Check.Fails(portfolio.SetDefaultLocale("ka", clock), "translation.primary",
            "the default cannot move onto a language the profile is translated into");
        Check.True(portfolio.DomainEvents.OfType<ProfileUpdated>().Any(), "translating the profile announces a profile change");
        Check.Ok(portfolio.RemoveProfileTranslation("KA", clock), "a translation can be removed, whatever the case of the code");
        Check.Fails(portfolio.RemoveProfileTranslation("ka", clock), "translation.not_found", "but only once");

        // The bug this was written after. The public CV is built from exactly these lists and is
        // cached for ten minutes under one tag; the mutators that write them announced nothing, so
        // editing a job title left the published CV serving the previous one until the entry
        // expired. Asserted on the event rather than on the stored value, because the stored value
        // was always right - it was the telling that was missing, and nothing failed without it.
        Check.True(portfolio.DomainEvents.OfType<PortfolioContentChanged>().Any(e => e.Area == "Languages"),
            "replacing languages announces that public content changed");
        Check.True(portfolio.DomainEvents.OfType<PortfolioContentChanged>().Any(e => e.Area == "Certificates"),
            "and so does replacing certificates");

        var tech = TechnologyId.New();
        var sixteen = Enumerable.Range(0, 16)
            .Select(_ => SkillEmphasis.Create(TechnologyId.New(), SkillTier.Secondary).Value)
            .ToList();
        Check.Fails(portfolio.ReplaceSkillEmphases(sixteen, clock), "portfolio.skills_limit", "16 curated skills rejected");
        Check.Fails(portfolio.ReplaceSkillEmphases(new[]
            {
                SkillEmphasis.Create(tech, SkillTier.Primary).Value,
                SkillEmphasis.Create(tech, SkillTier.Secondary).Value
            }, clock),
            "portfolio.skills_duplicate", "duplicate technology emphasis rejected");

        // BUILD-PLAN M13 and M22. Learning through Proficient are self-assessment and cost a
        // reader nothing to discount; Advanced and Expert are the two that carry weight in a
        // hiring conversation, so they are the two that must point at work.
        Check.Fails(SkillEmphasis.Create(tech, SkillTier.Primary, null, SkillLevel.Expert),
            "skill.evidence_required", "Expert with nothing behind it is refused");
        Check.Fails(SkillEmphasis.Create(tech, SkillTier.Primary, null, SkillLevel.Advanced),
            "skill.evidence_required", "and so is Advanced");

        Check.Ok(SkillEmphasis.Create(tech, SkillTier.Primary, null, SkillLevel.Proficient),
            "while Proficient needs none - it claims less, so it proves less");
        Check.Ok(SkillEmphasis.Create(tech, SkillTier.Primary, null, SkillLevel.Expert,
                evidence: new[] { WorkItemId.New() }),
            "and Expert is accepted the moment it cites work");
        Check.Ok(SkillEmphasis.Create(tech, SkillTier.Primary, null, level: null),
            "a skill with no level stated is not a claim at all, so it needs no proof");
        Check.Ok(portfolio.ReplaceSkillEmphases(new[]
            {
                SkillEmphasis.Create(tech, SkillTier.Primary, "3 projects incl. this site", SkillLevel.Advanced,
                    evidence: new[] { WorkItemId.New() }).Value,
                SkillEmphasis.Create(TechnologyId.New(), SkillTier.Secondary).Value
            }, clock), "curated skills replaced");

        var period = DateRange.Create(new DateOnly(2025, 1, 1), null).Value;
        var nine = Enumerable.Range(0, 9).Select(i => $"Point {i}").ToList();
        Check.Fails(ExperienceEntry.Create("Dev", "Upwork", period, highlights: nine),
            "experience.highlights", "9 highlights rejected");
        Check.Fails(ExperienceEntry.Create(" ", "Upwork", period), "experience.fields", "blank role rejected");
        Check.Fails(ExperienceEntry.Create("Dev", "Upwork", period, location: new string('t', 101)),
            "experience.location", "a 101-character place rejected");
        Check.Fails(ExperienceEntry.Create("Dev", "Upwork", period,
                technologies: Enumerable.Range(0, 13).Select(_ => TechnologyId.New()).ToList()),
            "experience.technologies_limit", "thirteen technologies on a job rejected: a row's tags, not its whole stack");
        var twice = TechnologyId.New();
        Check.Fails(ExperienceEntry.Create("Dev", "Upwork", period, technologies: new[] { twice, twice }),
            "experience.technologies_duplicate", "the same technology twice on a job rejected");
        var placed = ExperienceEntry.Create("Backend Engineer", "Lumen Studio", period, location: "  Tbilisi  ",
            technologies: new[] { twice }).Value;
        Check.True(placed.Location == "Tbilisi" && placed.Technologies.SequenceEqual(new[] { twice }),
            "a job keeps its place, trimmed, and its tools in the owner's order");
        Check.True(ExperienceEntry.Create("Dev", "Upwork", period, location: "   ").Value.Location is null,
            "a blank place is no place");

        var exp = ExperienceEntry.Create("Freelance Fullstack Developer", "Upwork", period,
            type: EmploymentType.Freelance,
            highlights: new[] { "Delivered Chrome extension with 392 tests", "Built Cloudflare Worker backend" }).Value;
        Check.True(exp.Type == EmploymentType.Freelance, "experience with type and highlights accepted");

        var eduPeriod = DateRange.Create(new DateOnly(2024, 1, 1), new DateOnly(2025, 1, 1)).Value;
        var edu = EducationEntry.Create("IT Academy Step Georgia", "Fullstack Development", eduPeriod).Value;

        Check.Ok(portfolio.ReplaceExperience(new[] { exp }, clock), "experience replaced");
        Check.Ok(portfolio.ReplaceEducation(new[] { edu }, clock), "education replaced");
        Check.True(portfolio.Experience.Count == 1 && portfolio.Education.Count == 1, "entries stored");
    }
}
