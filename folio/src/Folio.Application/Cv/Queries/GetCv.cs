using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Portfolios;
using Folio.Domain.Work;
using Folio.Domain.Work.Facets;

namespace Folio.Application.Cv;

/// <summary>
/// <paramref name="Focus"/> is the discipline the reader came for. ARCHITECTURE 02.5 specifies
/// <c>?lens=Recruiter&amp;focus=backend</c> and says exactly what it may do: <em>focus changes the
/// order and the emphasis, not the membership</em>.
/// <para><paramref name="Face"/> is the face the reader is viewing the site as (a profession's
/// slug). It speaks the way About speaks for that face: the face's headline and bio, and the
/// history - experience, education, certificates, skills - narrowed by the face's disciplines,
/// an entry with no disciplines kept, as on the page. The pieces are the face's pieces, as its
/// Work page shows them: the owner's pick where it is the face's, else the lens's cut of them.
/// An unknown face is no face.</para>
/// </summary>
public sealed record GetCvQuery(string PortfolioSlug, string Lens, Guid? Focus = null, string? Language = null,
    string? Face = null) : IQuery<CvDto>;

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

        // What the owner shaped for this reader: the headline, the parts and their order, the
        // pieces put forward. Everything below reads the same records; this only decides what
        // is printed, never what is true.
        var shape = portfolio.CvSettings.For(lens.Value);
        var printed = shape.Sections.Where(s => s.Visible).Select(s => s.Section).ToList();
        bool Prints(CvSection section) => printed.Contains(section);

        // The face, read the way the public site reads it (SiteStore.shows): an entry is shown
        // when it names none of the disciplines, or one of the face's.
        var face = q.Face is { Length: > 0 } wanted
            ? portfolio.Professions.FirstOrDefault(p => string.Equals(p.Slug.Value, wanted, StringComparison.OrdinalIgnoreCase))
            : null;
        bool Shows(IReadOnlyList<DisciplineId> ids) =>
            face is null || ids.Count == 0 || ids.Any(face.Disciplines.Contains);
        var (faceHeadline, faceBio) = face is null ? (null, null) : portfolio.FaceIn(face, q.Language);

        // As a face, the face's pieces only - what its Work page lists.
        var items = (await _work.ListAll(portfolio.Id, publishedOnly: true, ct))
            .Where(w => Shows(w.Disciplines))
            .ToList();

        // A client cares what it looked like; an engineer cares how it was built. The test is
        // now "does this carry code" rather than "is this a software project", which is the same
        // question asked of an item that can also be a game or a film.
        var byLens = lens.Value switch
        {
            CvLens.Client => items.OrderBy(w => w.Has(FacetKind.Code) ? 1 : 0).ToList(),
            _ => items.OrderBy(w => w.Has(FacetKind.Code) ? 0 : 1).ToList()
        };

        // Focus leans the order and nothing else. Membership is decided by the cut below, which
        // is the only place anything is dropped.
        var ordered = q.Focus is { } lean
            ? byLens.OrderBy(w => w.Disciplines.Contains(new DisciplineId(lean)) ? 0 : 1).ToList()
            : byLens;

        var take = lens.Value == CvLens.Recruiter ? 4 : ordered.Count;

        // The owner's pick, in the owner's order, wins over the lens's cut; a piece that has
        // since been unpublished simply drops out, it is not a hole on the page.
        // As a face, the pick keeps what is the face's; a pick with nothing of the face's leaves
        // the cut to choose, rather than a CV with no work on it.
        var picked = shape.Projects.Select(id => items.FirstOrDefault(w => w.Id == id)).Where(w => w is not null).Select(w => w!).ToList();
        ordered = shape.Projects.Count > 0 && (face is null || picked.Count > 0) ? picked : Covering(ordered, take);

        // One query for every discipline named across the whole CV, in the same shape the
        // technology names already use. Per project it would be a query per row, which is the
        // N+1 ARCHITECTURE 06's registry exists to keep out.
        var practices = await DisciplineNames.For(
            _disciplines, ordered.SelectMany(w => w.Disciplines), ct);

        // Every technology the CV can print - the skills and the stacks of the pieces it shows -
        // named in one read. An id that names nothing is left out, the way an unknown practice
        // is: the page never prints an id where a reader expects a word.
        var names = await TechnologyNames.For(_technologies,
            portfolio.Skills.Select(s => s.Technology)
                .Concat(ordered.SelectMany(w => w.Facet<CodeFacet>()?.TechStack ?? Array.Empty<TechnologyId>())),
            ct);
        string? Named(TechnologyId id) => names.TryGetValue(id.Value, out var n) ? n : null;

        var projects = ordered.Select(w => new CvProjectDto(
            w.InLanguage(q.Language).Title,
            w.InLanguage(q.Language).Summary,
            lens.Value == CvLens.Engineer ? w.Facet<CodeFacet>()?.Repository?.Value : null,
            w.Facet<CodeFacet>() is { } code
                ? code.TechStack.Select(Named).OfType<string>().ToList()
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
            .Where(s => Shows(s.Disciplines))
            .Where(s => lens.Value != CvLens.Recruiter || s.Tier == SkillTier.Primary)
            .Select(s => Named(s.Technology))
            .OfType<string>()
            .ToList();

        var awards = ordered
            .SelectMany(w => w.Awards.Select(a => new CvAwardDto(a.Title, a.Issuer, a.ReceivedOn, w.InLanguage(q.Language).Title)))
            .Concat(portfolio.Awards.Select(a => new CvAwardDto(a.Title, a.Issuer, a.ReceivedOn, null)))
            .OrderByDescending(a => a.ReceivedOn)
            .ToList();

        return Result<CvDto>.Ok(new CvDto(
            lens.Value.ToString(),
            portfolio.Profile.FullName,
            faceHeadline ?? shape.Headline ?? portfolio.ProfileIn(q.Language).Headline,
            portfolio.LocationIn(q.Language),
            portfolio.Profile.Availability.ToString(),
            portfolio.Contact.Email.Value,
            portfolio.Contact.Phone?.Value,
            portfolio.Contact.Links.Select(l => new SocialLinkDto(l.Kind.ToString(), l.Label, l.Url.Value)).ToList(),
            Prints(CvSection.Summary) ? faceBio ?? portfolio.ProfileIn(q.Language).Bio : null,
            Prints(CvSection.Skills) ? skills : Array.Empty<string>(),
            Prints(CvSection.Projects) ? projects : Array.Empty<CvProjectDto>(),
            Prints(CvSection.Experience)
                ? portfolio.Experience
                    .Where(e => Shows(e.Disciplines))
                    .Select(e => new ExperienceDto(e.Role, e.Company, e.Period.Start, e.Period.End,
                        e.Type.ToString(), e.Summary,
                        lens.Value == CvLens.Recruiter ? e.Highlights.Take(3).ToList() : e.Highlights,
                        e.CompanyUrl?.Value, Location: e.Location))
                    .ToList()
                : Array.Empty<ExperienceDto>(),
            Prints(CvSection.Education)
                ? portfolio.Education
                    .Where(e => Shows(e.Disciplines))
                    .Select(e => new EducationDto(e.Institution, e.Program, e.Period.Start, e.Period.End, e.Description))
                    .ToList()
                : Array.Empty<EducationDto>(),
            Prints(CvSection.Certificates)
                ? portfolio.Certificates
                    .Where(c => Shows(c.Disciplines))
                    .Select(c => new CertificateDto(c.Title, c.Issuer, c.IssuedOn, c.CredentialUrl?.Value, c.Image?.Value,
                        CredentialId: c.CredentialId))
                    .ToList()
                : Array.Empty<CertificateDto>(),
            Prints(CvSection.Languages)
                ? portfolio.Languages.Select(l => new LanguageDto(l.Name, l.Proficiency.ToString())).ToList()
                : Array.Empty<LanguageDto>(),
            portfolio.ProfileIn(q.Language).Language,
            printed.Select(s => s.ToString()).ToList(),
            Prints(CvSection.Awards) ? awards : Array.Empty<CvAwardDto>()));
    }

    /// <summary>
    /// The cut, made so that no discipline falls to zero.
    ///
    /// <para>ARCHITECTURE 02 states the rule for this surface in four words — <em>weighted, never
    /// single-discipline</em> — and 02.5b gives the reason: a discipline hidden by omission is a
    /// lie, and it destroys the argument the whole portfolio exists to make. The Recruiter lens
    /// takes four projects from a list ordered by whether they carry code, so an owner with four
    /// backend projects had a CV with no film and no game on it at all. Silently, and exactly for
    /// the reader most likely to conclude that the film work was decorative.</para>
    ///
    /// <para>Coverage first, preference second: one representative of each discipline in the
    /// order already chosen, then the remaining slots filled from that same order. When there are
    /// more disciplines than slots the earlier ones win, which is the lens and the focus doing
    /// their job — the guarantee is that the cut never invents a silo, not that it can fit
    /// everything into four.</para>
    /// </summary>
    private static List<WorkItem> Covering(List<WorkItem> ordered, int take)
    {
        if (take >= ordered.Count) return ordered;

        var represented = new HashSet<DisciplineId>();
        var chosen = new List<WorkItem>(take);

        foreach (var item in ordered)
        {
            if (chosen.Count == take) break;
            if (item.Disciplines.Any(d => represented.Add(d))) chosen.Add(item);
        }

        foreach (var item in ordered)
        {
            if (chosen.Count == take) break;
            if (!chosen.Contains(item)) chosen.Add(item);
        }

        // Back into the order the lens and the focus asked for. The pass above decides what
        // survives; it has no business deciding what comes first.
        return ordered.Where(chosen.Contains).ToList();
    }

    private static string Period(DateRange range) =>
        $"{range.Start:yyyy-MM} — {(range.End is { } end ? end.ToString("yyyy-MM") : "present")}";
}
