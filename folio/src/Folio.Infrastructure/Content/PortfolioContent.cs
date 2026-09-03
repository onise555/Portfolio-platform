using Folio.Domain.Common;
using Folio.Domain.Portfolios;
using Folio.Infrastructure.Persistence.Json;

namespace Folio.Infrastructure.Content;

/// <summary>
/// What a snapshot of a portfolio contains, and what it deliberately leaves out.
///
/// <para>The edited parts: profile, contact, sections with their whole composition, showcase,
/// skills, languages, certificates, experience, education, SEO. Those are the page.</para>
///
/// <para>Left out, and this is the answer to why portfolio rollback was harder than work-item
/// rollback: the slug, the publication state and the theme. A slug restore would silently move a
/// published URL, which redirects exist to handle. State would un-publish. And the theme is a
/// reference to a separate aggregate the owner may have since edited or deleted - restoring an
/// id that now points at nothing would be an undo that broke the page it was undoing on.</para>
///
/// <para>So a portfolio rollback restores the content of the page and leaves its address, its
/// visibility and its design system alone. That is a narrower promise than "put it back", and it
/// is the one that can be kept.</para>
/// </summary>
public sealed record PortfolioContent(
    ProfileSnap Profile,
    ContactSnap Contact,
    SeoSnap Seo,
    IReadOnlyList<SectionSnap> Sections,
    IReadOnlyList<Guid> Showcase,
    IReadOnlyList<SkillSnap> Skills,
    IReadOnlyList<LanguageSnap> Languages,
    IReadOnlyList<CertificateSnap> Certificates,
    IReadOnlyList<ExperienceSnap> Experience,
    IReadOnlyList<EducationSnap> Education)
{
    public static PortfolioContent From(Portfolio p) =>
        new(PortfolioMap.From(p.Profile),
            PortfolioMap.From(p.Contact),
            ContentMap.From(p.Seo),
            p.Sections.Select(PortfolioMap.From).ToList(),
            p.Showcase.Select(w => w.Value).ToList(),
            p.Skills.Select(PortfolioMap.From).ToList(),
            p.Languages.Select(PortfolioMap.From).ToList(),
            p.Certificates.Select(PortfolioMap.From).ToList(),
            p.Experience.Select(PortfolioMap.From).ToList(),
            p.Education.Select(PortfolioMap.From).ToList());

    /// <summary>
    /// Puts the content back through the domain's own mutators, so a stored version that would no
    /// longer be legal is refused rather than forced in behind the rules.
    /// </summary>
    public Result RestoreOnto(Portfolio p, IDateTimeProvider clock)
    {
        // A rollback is an edit like any other, so every mutator here raises its event and the
        // caches are evicted. Restoring silently would leave every cached page showing the
        // version the owner just rolled away from - which for a while was exactly what happened
        // for nine of these ten, because only UpdateProfile announced itself.
        var profile = p.UpdateProfile(PortfolioMap.To(Profile), clock);
        if (profile.IsFailure) return profile;

        var contact = p.UpdateContact(PortfolioMap.To(Contact), clock);
        if (contact.IsFailure) return contact;

        var seo = p.UpdateSeo(ContentMap.To(Seo), clock);
        if (seo.IsFailure) return seo;

        var sections = p.ReplaceSections(Sections.Select(PortfolioMap.To).ToList(), clock);
        if (sections.IsFailure) return sections;

        var showcase = p.SetShowcase(Showcase.Select(w => new WorkItemId(w)).ToList(), clock);
        if (showcase.IsFailure) return showcase;

        var skills = p.ReplaceSkillEmphases(Skills.Select(PortfolioMap.To).ToList(), clock);
        if (skills.IsFailure) return skills;

        var languages = p.ReplaceLanguages(Languages.Select(PortfolioMap.To).ToList(), clock);
        if (languages.IsFailure) return languages;

        var certificates = p.ReplaceCertificates(Certificates.Select(PortfolioMap.To).ToList(), clock);
        if (certificates.IsFailure) return certificates;

        var experience = p.ReplaceExperience(Experience.Select(PortfolioMap.To).ToList(), clock);
        if (experience.IsFailure) return experience;

        return p.ReplaceEducation(Education.Select(PortfolioMap.To).ToList(), clock);
    }
}
