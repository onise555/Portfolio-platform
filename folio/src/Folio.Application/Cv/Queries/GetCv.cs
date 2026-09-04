using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Portfolios;
using Folio.Domain.Work;
using Folio.Domain.Work.Facets;

namespace Folio.Application.Cv;

public sealed record GetCvQuery(string PortfolioSlug, string Lens) : IQuery<CvDto>;

/// <summary>
/// One dataset, three audiences. The lens does not invent content — it decides how much of
/// the same truth is worth a reader's attention:
/// Recruiter — one page: results, stack, dates. Engineer — depth: repositories and decisions.
/// Client — outcomes: media and design work first, no repository links.
/// </summary>
public sealed class GetCvHandler : IQueryHandler<GetCvQuery, CvDto>
{
    private readonly IPortfolioRepository _portfolios;
    private readonly IWorkItemRepository _work;
    private readonly ITechnologyRepository _technologies;
    private readonly IDisciplineRepository _disciplines;

    public GetCvHandler(
        IPortfolioRepository portfolios, IWorkItemRepository work,
        ITechnologyRepository technologies, IDisciplineRepository disciplines)
    {
        _portfolios = portfolios;
        _work = work;
        _technologies = technologies;
        _disciplines = disciplines;
    }

    public async Task<Result<CvDto>> Handle(GetCvQuery q, CancellationToken ct)
    {
        var lens = Mapping.ToEnum<CvLens>(q.Lens, "cv.lens");
        if (lens.IsFailure) return Result<CvDto>.Fail(lens.Error);

        var portfolio = await _portfolios.GetBySlug(q.PortfolioSlug, ct);
        if (portfolio is null || portfolio.State != PublicationState.Published)
            return Result<CvDto>.Fail(ApplicationErrors.PortfolioNotFound);

        var names = await TechnologyNames.For(_technologies, portfolio, ct);


        var items = await _work.ListAll(portfolio.Id, publishedOnly: true, ct);

        // A client cares what it looked like; an engineer cares how it was built. The test is
        // now "does this carry code" rather than "is this a software project", which is the same
        // question asked of an item that can also be a game or a film.
        var ordered = lens.Value switch
        {
            CvLens.Client => items.OrderBy(w => w.Has(FacetKind.Code) ? 1 : 0).ToList(),
            _ => items.OrderBy(w => w.Has(FacetKind.Code) ? 0 : 1).ToList()
        };

        var take = lens.Value == CvLens.Recruiter ? 4 : ordered.Count;

        // One query for every discipline named across the whole CV, in the same shape the
        // technology names already use. Per project it would be a query per row, which is the
        // N+1 ARCHITECTURE 06's registry exists to keep out.
        var practices = await DisciplineNames.For(
            _disciplines, ordered.Take(take).SelectMany(w => w.Disciplines), ct);

        var projects = ordered.Take(take).Select(w => new CvProjectDto(
            w.Title,
            w.Summary,
            lens.Value == CvLens.Engineer ? w.Facet<CodeFacet>()?.Repository?.Value : null,
            w.Facet<CodeFacet>() is { } code
                ? code.TechStack.Select(t => names.TryGetValue(t.Value, out var n) ? n : t.ToString()).ToList()
                : Array.Empty<string>(),
            Period(w.Period),
            // Design first, then film: an item can hold both facets, and the design client is the
            // commissioning one where they differ.
            w.Facet<DesignFacet>()?.Client?.Name ?? w.Facet<FilmFacet>()?.Client?.Name,
            w.Disciplines
                .Select(d => practices.TryGetValue(d, out var name) ? name : null)
                .Where(name => name is not null)
                .Select(name => name!)
                .ToList())).ToList();

        var skills = portfolio.Skills
            .Where(s => lens.Value != CvLens.Recruiter || s.Tier == SkillTier.Primary)
            .Select(s => names.TryGetValue(s.Technology.Value, out var n) ? n : s.Technology.ToString())
            .ToList();

        return Result<CvDto>.Ok(new CvDto(
            lens.Value.ToString(),
            portfolio.Profile.FullName,
            portfolio.Profile.Headline,
            portfolio.Profile.Location,
            portfolio.Profile.Availability.ToString(),
            portfolio.Contact.Email.Value,
            portfolio.Contact.Phone?.Value,
            portfolio.Contact.Links.Select(l => new SocialLinkDto(l.Kind.ToString(), l.Label, l.Url.Value)).ToList(),
            portfolio.Profile.Bio,
            skills,
            projects,
            portfolio.Experience
                .Select(e => new ExperienceDto(e.Role, e.Company, e.Period.Start, e.Period.End,
                    e.Type.ToString(), e.Summary,
                    lens.Value == CvLens.Recruiter ? e.Highlights.Take(3).ToList() : e.Highlights,
                    e.CompanyUrl?.Value))
                .ToList(),
            portfolio.Education
                .Select(e => new EducationDto(e.Institution, e.Program, e.Period.Start, e.Period.End, e.Description))
                .ToList(),
            portfolio.Certificates
                .Select(c => new CertificateDto(c.Title, c.Issuer, c.IssuedOn, c.CredentialUrl?.Value, c.Image?.Value))
                .ToList(),
            portfolio.Languages.Select(l => new LanguageDto(l.Name, l.Proficiency.ToString())).ToList()));
    }

    private static string Period(DateRange range) =>
        $"{range.Start:yyyy-MM} — {(range.End is { } end ? end.ToString("yyyy-MM") : "present")}";
}

public enum CvLens { Recruiter, Engineer, Client }
