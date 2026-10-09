using Folio.Domain.Feedbacks;
using Folio.Domain.Portfolios;
using Folio.Domain.Sharing;

namespace Folio.Application.Contracts;

public static class PortfolioProjection
{
    /// <summary>
    /// The visitor-facing shape, as one particular reader sees it.
    ///
    /// <para><paramref name="lens"/> is who is reading, when that is known - a share link says so,
    /// an anonymous visit does not. ARCHITECTURE 18, item 34: <c>LensSpec</c> was built onto
    /// sections and blocks and nothing ever consulted it, so a section marked for engineers was
    /// shown to everybody and the claim both documents lead with - "sections appear and disappear
    /// between Engineer and Client" - had data behind it and no behaviour.</para>
    ///
    /// <para>No lens means everything, rather than nothing. A reader nobody identified is shown
    /// the whole page, which is what an unrestricted section already means and the only default
    /// that cannot empty a portfolio by accident.</para>
    /// </summary>
    public static PortfolioPublicDto ToPublic(
        Portfolio p,
        IReadOnlyDictionary<Guid, string>? technologyNames = null,
        AudienceLens? lens = null,
        IReadOnlyList<MediaRefDto>? media = null,
        IReadOnlyDictionary<Guid, WorkRefDto>? work = null,
        string? language = null) =>
        new(
            p.Id.Value, p.Slug.Value, p.Profile.FullName, p.ProfileIn(language).Headline, p.ProfileIn(language).Bio,
            p.LocationIn(language), p.Profile.Avatar?.Value, p.Profile.Availability.ToString(),
            p.ProfileIn(language).AvailabilityNote, p.ThemeId?.Value,
            new ContactDto(
                p.Contact.Email.Value, p.Contact.Phone?.Value, p.Contact.BookingUrl?.Value,
                p.Contact.Links.Select(l => new SocialLinkDto(l.Kind.ToString(), l.Label, l.Url.Value)).ToList()),
            p.Sections
                .Where(s => lens is not { } who || s.Lens is null || s.Lens.IsVisibleTo(who))
                .Select(s => new SectionDto(
                    s.Kind.ToString(), s.Key.Value, s.Order, s.IsVisible, p.SectionTitleIn(s, language),
                    WorkFilterMapper.FromDomain(s.Filter),
                    CompositionMapper.FromDomain(s.Layout),
                    CompositionMapper.FromDomain(s.Motion),
                    CompositionMapper.FromDomain(s.Style),
                    // Read back, or the field is write-only: the owner sets a lens, reloads the
                    // editor, sees nothing there, and their next save carries the null over the
                    // choice they made. Every other spec on this section is returned for exactly
                    // that reason and this one was not, because it was returned by nothing.
                    CompositionMapper.FromDomain(s.Lens),
                    CompositionMapper.FromDomain(s.Card),
                    (s.Faces ?? []).Select(f => f.Value).ToList()))
                .ToList(),
            p.Showcase.Select(id => id.Value).ToList(),
            p.Skills
                .Select(s => new SkillDto(
                    s.Technology.Value,
                    technologyNames is not null && technologyNames.TryGetValue(s.Technology.Value, out var name) ? name : null,
                    s.Tier.ToString(), s.Level?.ToString(), s.Note,
                    s.Disciplines.Select(d => d.Value).ToList(),
                    s.Evidence.Select(e => e.Value).ToList(),
                    work is null
                        ? null
                        : s.Evidence.Select(e => work.GetValueOrDefault(e.Value)).OfType<WorkRefDto>().ToList()))
                .ToList(),
            p.Languages.Select(l => new LanguageDto(l.Name, l.Proficiency.ToString())).ToList(),
            p.Certificates
                .Select(c => new CertificateDto(c.Title, c.Issuer, c.IssuedOn, c.CredentialUrl?.Value,
                    c.Image?.Value, c.Disciplines.Select(d => d.Value).ToList(), c.CredentialId))
                .ToList(),
            p.Experience
                .Select(e => new ExperienceDto(e.Role, e.Company, e.Period.Start, e.Period.End,
                    e.Type.ToString(), e.Summary, e.Highlights, e.CompanyUrl?.Value,
                    e.Disciplines.Select(d => d.Value).ToList(), e.Logo?.Value, e.Location,
                    e.Technologies.Select(t => t.Value).ToList()))
                .ToList(),
            p.Education
                .Select(e => new EducationDto(e.Institution, e.Program, e.Period.Start, e.Period.End,
                    e.Description, e.Disciplines.Select(d => d.Value).ToList(), e.Logo?.Value))
                .ToList(),
            // In the language served: each face's headline and bio from the translation, falling
            // back to the face's own words and then to the profile's bio. The owner's read (no
            // language) gets the face's own words, bio null where the face has none, to edit.
            p.Professions.Select(pr =>
                {
                    var (headline, bio) = language is null ? (pr.Headline, pr.Bio) : p.FaceIn(pr, language);
                    return new ProfessionDto(
                        pr.Slug.Value, pr.Title, headline, pr.Disciplines.Select(d => d.Value).ToList(), pr.IsDefault,
                        pr.ShortLabel, pr.Lens?.ToString(), bio);
                })
                .ToList(),
            new SeoDto(p.Seo.MetaTitle, p.Seo.MetaDescription, p.Seo.OgImage?.Value),
            media ?? [],
            p.DefaultLocale,
            ToDto(p.FeedbackPolicy),
            p.ProfileIn(language).Language,
            p.TranslationLanguages,
            language is null ? p.Profile.ResponseTime : p.ResponseTimeIn(language));

    public static PortfolioAdminDto ToAdmin(Portfolio p, IReadOnlyDictionary<Guid, string>? technologyNames = null) =>
        new(ToPublic(p, technologyNames), p.OwnerId.Value, p.State.ToString(), p.PublishedAt,
            ToDto(p.FeedbackPolicy), CvSettingsMapper.ToDto(p.CvSettings),
            p.Awards.Select(a => new AwardDto(a.Title, a.Issuer, a.ReceivedOn, a.Note, a.Url?.Value)).ToList());

    public static PortfolioSummaryDto ToSummary(Portfolio p) =>
        new(p.Id.Value, p.Slug.Value, p.Profile.FullName, p.Profile.Headline, p.State.ToString());

    public static FeedbackPolicyDto ToDto(FeedbackPolicy policy) =>
        new(policy.AcceptsFeedback, policy.RequiresApproval, policy.AllowsAnonymous, policy.RequiresRating);
}
