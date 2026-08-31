using Folio.Domain.Feedbacks;
using Folio.Domain.Portfolios;

namespace Folio.Application.Contracts;

public static class PortfolioProjection
{
    public static PortfolioPublicDto ToPublic(Portfolio p, IReadOnlyDictionary<Guid, string>? technologyNames = null) =>
        new(
            p.Id.Value, p.Slug.Value, p.Profile.FullName, p.Profile.Headline, p.Profile.Bio,
            p.Profile.Location, p.Profile.Avatar?.Value, p.Profile.Availability.ToString(),
            p.Profile.AvailabilityNote, p.ThemeId?.Value,
            new ContactDto(
                p.Contact.Email.Value, p.Contact.Phone?.Value, p.Contact.BookingUrl?.Value,
                p.Contact.Links.Select(l => new SocialLinkDto(l.Kind.ToString(), l.Label, l.Url.Value)).ToList()),
            p.Sections
                .Select(s => new SectionDto(
                    s.Kind.ToString(), s.Key.Value, s.Order, s.IsVisible, s.CustomTitle,
                    WorkFilterMapper.FromDomain(s.Filter),
                    CompositionMapper.FromDomain(s.Layout),
                    CompositionMapper.FromDomain(s.Motion),
                    CompositionMapper.FromDomain(s.Style)))
                .ToList(),
            p.Showcase.Select(id => id.Value).ToList(),
            p.Skills
                .Select(s => new SkillDto(
                    s.Technology.Value,
                    technologyNames is not null && technologyNames.TryGetValue(s.Technology.Value, out var name) ? name : null,
                    s.Tier.ToString(), s.Level?.ToString(), s.Note,
                    s.Disciplines.Select(d => d.Value).ToList(),
                    s.Evidence.Select(e => e.Value).ToList()))
                .ToList(),
            p.Languages.Select(l => new LanguageDto(l.Name, l.Proficiency.ToString())).ToList(),
            p.Certificates
                .Select(c => new CertificateDto(c.Title, c.Issuer, c.IssuedOn, c.CredentialUrl?.Value, c.Image?.Value))
                .ToList(),
            p.Awards
                .Select(a => new AwardDto(a.Title, a.Issuer, a.ReceivedOn, a.Note, a.Url?.Value))
                .ToList(),
            p.Experience
                .Select(e => new ExperienceDto(e.Role, e.Company, e.Period.Start, e.Period.End,
                    e.Type.ToString(), e.Summary, e.Highlights, e.CompanyUrl?.Value))
                .ToList(),
            p.Education
                .Select(e => new EducationDto(e.Institution, e.Program, e.Period.Start, e.Period.End, e.Description))
                .ToList(),
            new SeoDto(p.Seo.MetaTitle, p.Seo.MetaDescription));

    public static PortfolioAdminDto ToAdmin(Portfolio p, IReadOnlyDictionary<Guid, string>? technologyNames = null) =>
        new(ToPublic(p, technologyNames), p.OwnerId.Value, p.State.ToString(), p.PublishedAt,
            ToDto(p.FeedbackPolicy));

    public static PortfolioSummaryDto ToSummary(Portfolio p) =>
        new(p.Id.Value, p.Slug.Value, p.Profile.FullName, p.Profile.Headline, p.State.ToString());

    public static FeedbackPolicyDto ToDto(FeedbackPolicy policy) =>
        new(policy.AcceptsFeedback, policy.RequiresApproval, policy.AllowsAnonymous, policy.RequiresRating);
}
