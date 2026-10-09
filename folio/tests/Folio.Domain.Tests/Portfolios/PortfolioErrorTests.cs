using Folio.Domain.Common;
using Folio.Domain.Portfolios;
using Folio.TestKit;

namespace Folio.Domain.Tests;

/// <summary>
/// The portfolio's remaining stable error codes, each provoked once (BUILD-PLAN C45): the
/// profile and its translation, the About entries, the contact block and the list caps.
/// </summary>
public static class PortfolioErrorTests
{
    public static void Run()
    {
        Check.Section("Portfolios / Error codes");

        Check.Fails(Profile.Create("  "), "profile.fullname", "blank full name rejected");
        Check.Fails(Profile.Create("Onise", headline: new string('h', 121)), "profile.headline", "121-character headline rejected");
        Check.Fails(Profile.Create("Onise", bio: new string('b', 2001)), "profile.bio", "2001-character bio rejected");
        Check.Fails(Profile.Create("Onise", availabilityNote: new string('n', 201)),
            "profile.availability_note", "over-long availability note rejected");
        Check.Fails(Profile.Create("Onise", responseTime: new string('r', Profile.MaxResponseTime + 1)),
            "profile.response_time", "an 81-character answer time rejected");
        Check.True(Profile.Create("Onise", responseTime: "  Two days, usually sooner  ").Value.ResponseTime == "Two days, usually sooner"
                   && Profile.Create("Onise", responseTime: "   ").Value.ResponseTime is null,
            "and a given one is trimmed, a blank one is none");
        Check.Fails(ProfileTranslation.Create("ka", null, null, null, responseTime: new string('r', Profile.MaxResponseTime + 1)),
            "profile.response_time", "and the translation keeps the same ceiling");
        var answersInKa = ProfileTranslation.Create("ka", null, null, null, responseTime: "ორ დღეში, ხშირად უფრო ადრე");
        Check.True(answersInKa.IsSuccess && answersInKa.Value.ResponseTime == "ორ დღეში, ხშირად უფრო ადრე",
            "a translation may say only how soon the owner answers");
        var twentyOne = Enumerable.Range(0, ProfileTranslation.MaxSectionTitles + 1)
            .ToDictionary(i => $"section-{i}", i => $"სათაური {i}");
        Check.Fails(ProfileTranslation.Create("ka", "ბექენდ ინჟინერი", null, null, twentyOne),
            "translation.section_titles", "21 translated section titles rejected");

        var period = DateRange.Create(new DateOnly(2017, 9, 1), new DateOnly(2021, 6, 30)).Value;
        var discipline = DisciplineId.New();
        var six = Enumerable.Range(0, 6).Select(_ => DisciplineId.New()).ToList();
        Check.Fails(EducationEntry.Create("  ", "Computer Science", period), "education.fields", "blank institution rejected");
        Check.Fails(EducationEntry.Create("TSU", "Computer Science", period, description: new string('d', 301)),
            "education.description", "301-character education description rejected");
        Check.Fails(EducationEntry.Create("TSU", "Computer Science", period, disciplines: six),
            "education.disciplines_limit", "six disciplines on an education entry rejected");
        Check.Fails(EducationEntry.Create("TSU", "Computer Science", period, disciplines: new[] { discipline, discipline }),
            "education.disciplines_duplicate", "the same discipline twice on an education entry rejected");

        var issued = new DateOnly(2025, 1, 15);
        Check.Fails(CertificateEntry.Create("Fullstack", "IT Academy Step", issued, disciplines: six),
            "certificate.disciplines_limit", "six disciplines on a certificate rejected");
        Check.Fails(CertificateEntry.Create("Fullstack", "IT Academy Step", issued, disciplines: new[] { discipline, discipline }),
            "certificate.disciplines_duplicate", "the same discipline twice on a certificate rejected");
        Check.Fails(CertificateEntry.Create("Azure Developer Associate", "Microsoft", issued, credentialId: new string('A', 81)),
            "certificate.credential_id", "an 81-character credential id rejected");
        Check.True(CertificateEntry.Create("Azure Developer Associate", "Microsoft", issued, credentialId: " AZ-204 ").Value.CredentialId == "AZ-204",
            "a certificate keeps the issuer's number for it, trimmed");

        Check.Fails(ExperienceEntry.Create("Dev", "Upwork", period, summary: new string('s', 501)),
            "experience.summary_long", "501-character experience summary rejected");
        Check.Fails(ExperienceEntry.Create("Dev", "Upwork", period, disciplines: six),
            "experience.disciplines_limit", "six disciplines on an experience entry rejected");
        Check.Fails(ExperienceEntry.Create("Dev", "Upwork", period, disciplines: new[] { discipline, discipline }),
            "experience.disciplines_duplicate", "the same discipline twice on an experience entry rejected");

        var github = WebUrl.Create("https://github.com/onise").Value;
        Check.Fails(SocialLink.Create(SocialKind.GitHub, github, label: new string('l', 41)),
            "social.label", "41-character social label rejected");
        var link = SocialLink.Create(SocialKind.GitHub, github).Value;
        Check.Fails(ContactInfo.Create(EmailAddress.Create("onise@example.com").Value, new[] { link, link }),
            "contact.links_duplicate", "the same social URL twice rejected");
        Check.Fails(SkillEmphasis.Create(TechnologyId.New(), SkillTier.Primary, note: new string('n', 201)),
            "skill.note_long", "201-character skill note rejected");

        var clock = new FixedClock();
        var portfolio = Some.Portfolio().Build();
        var exp = ExperienceEntry.Create("Dev", "Upwork", period).Value;
        Check.Fails(portfolio.ReplaceExperience(Enumerable.Repeat(exp, 21).ToList(), clock),
            "portfolio.experience_limit", "21 experience entries rejected");
        var edu = EducationEntry.Create("TSU", "Computer Science", period).Value;
        Check.Fails(portfolio.ReplaceEducation(Enumerable.Repeat(edu, 21).ToList(), clock),
            "portfolio.education_limit", "21 education entries rejected");
        var cert = CertificateEntry.Create("Fullstack", "IT Academy Step", issued).Value;
        Check.Fails(portfolio.ReplaceCertificates(Enumerable.Repeat(cert, 31).ToList(), clock),
            "portfolio.certificates_limit", "31 certificates rejected");
        var award = AwardEntry.Create("Best Short", "Tbilisi Film Week", issued).Value;
        Check.Fails(portfolio.ReplaceAwards(Enumerable.Repeat(award, 21).ToList(), clock),
            "portfolio.awards_limit", "21 awards rejected");
        Check.Ok(portfolio.ReplaceAwards(new[] { award }, clock), "the owner's own award kept");
        Check.True(portfolio.Awards.Count == 1
                && portfolio.DomainEvents.OfType<PortfolioContentChanged>().Any(e => e.Area == "Awards"),
            "and the change is announced, so the cached Awards section is dropped");
        var eleven = Enumerable.Range(0, 11)
            .Select(i => LanguageSkill.Create($"Language {i}", LanguageProficiency.Native).Value).ToList();
        Check.Fails(portfolio.ReplaceLanguages(eleven, clock), "portfolio.languages_limit", "11 languages rejected");
        Check.Fails(portfolio.SetDefaultLocale("fr", clock), "portfolio.locale", "a language the platform does not write in rejected");

        Check.Ok(portfolio.Publish(clock), "a complete portfolio publishes");
        Check.Fails(portfolio.Publish(clock), "portfolio.already_published", "publishing it again rejected");
    }
}
