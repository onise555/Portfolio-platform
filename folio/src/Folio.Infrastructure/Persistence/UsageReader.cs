using Folio.Application.Abstractions;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Portfolios;
using Folio.Domain.Work;
using Folio.Domain.Work.Facets;
using Microsoft.EntityFrameworkCore;

namespace Folio.Infrastructure.Persistence;

/// <summary>
/// Lists the places <see cref="ReferenceGuard"/> counts, one row per holder and field.
///
/// <para>Read in memory, for the guard's reason: nearly every reference lives inside a JSON
/// column - facets, blocks, skills, filters, evidence - which no provider can index into, and a
/// deployment holds one portfolio with tens of pieces. A screen opened by a person to see why a
/// delete was refused can afford reading them.</para>
///
/// <para>The bin is included. A piece in the bin still holds its references - restoring it
/// brings them back - and the guard counts it, so a list that left it out would explain three of
/// four places and leave the owner hunting for the fourth.</para>
/// </summary>
public sealed class UsageReader : IUsageReader
{
    private readonly FolioDbContext _db;

    public UsageReader(FolioDbContext db) => _db = db;

    public async Task<IReadOnlyList<UsageDto>> Find(ReferencedResource resource, Guid id, CancellationToken ct)
    {
        var work = await _db.WorkItems.AsNoTracking().IgnoreQueryFilters().ToListAsync(ct);
        var portfolios = await _db.Portfolios.AsNoTracking().ToListAsync(ct);

        var found = resource switch
        {
            ReferencedResource.Media => await Media(new MediaId(id), work, portfolios, ct),
            ReferencedResource.Technology => Technology(new TechnologyId(id), work, portfolios),
            ReferencedResource.Tool => Tool(new ToolId(id), work),
            ReferencedResource.Tag => await Tag(new TagId(id), work, portfolios, ct),
            ReferencedResource.Discipline => await Discipline(new DisciplineId(id), work, portfolios, ct),
            _ => new List<UsageDto>(),
        };

        return found
            .OrderBy(u => u.Kind, StringComparer.Ordinal)
            .ThenBy(u => u.Title, StringComparer.Ordinal)
            .ThenBy(u => u.Field, StringComparer.Ordinal)
            .ToList();
    }

    private static UsageDto Piece(WorkItem w, string field) =>
        new("WorkItem", w.Id.Value, w.DeletedAt is null ? w.Title : $"{w.Title} (in the bin)", field);

    private static UsageDto Part(string kind, Portfolio p, string title, string field) =>
        new(kind, p.Id.Value, title, field);

    private async Task<List<UsageDto>> Media(
        MediaId id, List<WorkItem> work, List<Portfolio> portfolios, CancellationToken ct)
    {
        var found = new List<UsageDto>();

        foreach (var w in work)
        {
            if (w.CoverImage == id) found.Add(Piece(w, "coverImage"));
            if (w.Seo.OgImage == id) found.Add(Piece(w, "seo.ogImage"));

            if (w.Blocks.Any(b => b switch
                {
                    MediaBlock m => m.Media == id,
                    ComparisonBlock c => c.Before == id || c.After == id,
                    _ => false,
                }))
                found.Add(Piece(w, "blocks"));

            if (w.Facet<FilmFacet>() is { } film && (film.Video == id || film.Poster == id))
                found.Add(Piece(w, film.Video == id ? "facets.film.video" : "facets.film.poster"));
            if (w.Facet<GameFacet>() is { } game)
            {
                if (game.Trailer == id) found.Add(Piece(w, "facets.game.trailer"));
                if (game.Systems.Any(s => s.Clip == id)) found.Add(Piece(w, "facets.game.systems"));
            }
            if (w.Facet<GalleryFacet>()?.Items.Any(i => i.Media == id) == true)
                found.Add(Piece(w, "facets.gallery.items"));
            if (w.Facet<BoardsFacet>()?.Boards.Any(b => b.Items.Any(i => i.Media == id)) == true)
                found.Add(Piece(w, "facets.boards.items"));
            if (w.Facet<SequenceFacet>()?.Panels.Any(p => p.Image == id || p.DeliveredShot == id) == true)
                found.Add(Piece(w, "facets.sequence.panels"));
            if (w.Facet<ProvenanceFacet>()?.Steps.Any(s => s.Output == id || s.References.Contains(id)) == true)
                found.Add(Piece(w, "facets.provenance.steps"));
        }

        foreach (var p in portfolios)
        {
            var name = p.Profile.FullName;
            if (p.Profile.Avatar == id) found.Add(Part("Portfolio", p, name, "profile.avatar"));
            if (p.Seo.OgImage == id) found.Add(Part("Portfolio", p, name, "seo.ogImage"));
            foreach (var c in p.Certificates.Where(c => c.Image == id))
                found.Add(Part("Certificate", p, c.Title, "certificates.image"));
            foreach (var e in p.Experience.Where(e => e.Logo == id))
                found.Add(Part("Experience", p, $"{e.Role}, {e.Company}", "experience.logo"));
            foreach (var e in p.Education.Where(e => e.Logo == id))
                found.Add(Part("Education", p, $"{e.Program}, {e.Institution}", "education.logo"));
        }

        foreach (var c in await _db.MediaCollections.AsNoTracking().ToListAsync(ct))
            if (c.Items.Any(i => i.Media == id))
                found.Add(new UsageDto("MediaCollection", c.Id.Value, c.Name, "items"));

        foreach (var s in await _db.SiteSettings.AsNoTracking().ToListAsync(ct))
        {
            if (s.Favicon == id) found.Add(new UsageDto("SiteSettings", s.Id.Value, s.SiteName, "favicon"));
            if (s.DefaultOgImage == id) found.Add(new UsageDto("SiteSettings", s.Id.Value, s.SiteName, "defaultOgImage"));
        }

        foreach (var u in await _db.Users.AsNoTracking().Where(u => u.Avatar == id).ToListAsync(ct))
            found.Add(new UsageDto("User", u.Id.Value, u.DisplayName, "avatar"));

        foreach (var page in await _db.Pages.AsNoTracking().ToListAsync(ct))
            if (page.Seo.OgImage == id)
                found.Add(new UsageDto("Page", page.Id.Value, page.Title, "seo.ogImage"));

        foreach (var t in await _db.Technologies.AsNoTracking().Where(t => t.Mark == id).ToListAsync(ct))
            found.Add(new UsageDto("Technology", t.Id.Value, t.Name, "mark"));

        foreach (var t in await _db.Tools.AsNoTracking().Where(t => t.Mark == id).ToListAsync(ct))
            found.Add(new UsageDto("Tool", t.Id.Value, t.Name, "mark"));

        foreach (var v in await _db.MediaAssets.AsNoTracking().Where(m => m.Poster == id).ToListAsync(ct))
            found.Add(new UsageDto("MediaAsset", v.Id.Value, v.Title ?? v.OriginalFileName ?? v.StorageKey, "poster"));

        return found;
    }

    private static List<UsageDto> Technology(TechnologyId id, List<WorkItem> work, List<Portfolio> portfolios)
    {
        var found = work
            .Where(w => w.Facet<CodeFacet>()?.TechStack.Contains(id) == true)
            .Select(w => Piece(w, "facets.code.techStack"))
            .ToList();

        foreach (var p in portfolios)
            if (p.Skills.Any(s => s.Technology == id))
                found.Add(Part("Skill", p, p.Profile.FullName, "skills"));

        return found;
    }

    private static List<UsageDto> Tool(ToolId id, List<WorkItem> work) =>
        work.Where(w => w.Facet<FilmFacet>()?.Tools.Contains(id) == true).Select(w => Piece(w, "facets.film.tools"))
            .Concat(work.Where(w => w.Facet<DesignFacet>()?.Tools.Contains(id) == true).Select(w => Piece(w, "facets.design.tools")))
            .ToList();

    private async Task<List<UsageDto>> Tag(
        TagId id, List<WorkItem> work, List<Portfolio> portfolios, CancellationToken ct)
    {
        var found = work.Where(w => w.Tags.Contains(id)).Select(w => Piece(w, "tags")).ToList();

        foreach (var p in portfolios)
            foreach (var s in p.Sections.Where(s => s.Filter.Tags.Contains(id)))
                found.Add(Part("Section", p, s.CustomTitle ?? s.Key.Value, "filter.tags"));

        foreach (var l in await _db.ShareLinks.AsNoTracking().ToListAsync(ct))
            if (l.Filter.Tags.Contains(id))
                found.Add(new UsageDto("ShareLink", l.Id.Value, l.Label, "filter.tags"));

        return found;
    }

    private async Task<List<UsageDto>> Discipline(
        DisciplineId id, List<WorkItem> work, List<Portfolio> portfolios, CancellationToken ct)
    {
        var found = work.Where(w => w.Disciplines.Contains(id)).Select(w => Piece(w, "disciplines")).ToList();
        found.AddRange(work.Where(w => w.Facet<DesignFacet>()?.Discipline == id).Select(w => Piece(w, "facets.design.discipline")));

        foreach (var p in portfolios)
        {
            foreach (var s in p.Sections.Where(s => s.Filter.Disciplines.Contains(id)))
                found.Add(Part("Section", p, s.CustomTitle ?? s.Key.Value, "filter.disciplines"));
            if (p.Skills.Any(s => s.Disciplines.Contains(id)))
                found.Add(Part("Skill", p, p.Profile.FullName, "skills.disciplines"));
            foreach (var e in p.Experience.Where(e => e.Disciplines.Contains(id)))
                found.Add(Part("Experience", p, $"{e.Role}, {e.Company}", "experience.disciplines"));
            foreach (var e in p.Education.Where(e => e.Disciplines.Contains(id)))
                found.Add(Part("Education", p, $"{e.Program}, {e.Institution}", "education.disciplines"));
            foreach (var c in p.Certificates.Where(c => c.Disciplines.Contains(id)))
                found.Add(Part("Certificate", p, c.Title, "certificates.disciplines"));
            foreach (var pr in p.Professions.Where(pr => pr.Disciplines.Contains(id)))
                found.Add(Part("Profession", p, pr.Title, "professions.disciplines"));
        }

        foreach (var t in await _db.Threads.AsNoTracking().ToListAsync(ct))
            if (t.Evidence.Any(e => e.Discipline == id))
                found.Add(new UsageDto("Thread", t.Id.Value, t.Title, "evidence.discipline"));

        foreach (var l in await _db.ShareLinks.AsNoTracking().ToListAsync(ct))
        {
            if (l.Focus == id) found.Add(new UsageDto("ShareLink", l.Id.Value, l.Label, "focus"));
            if (l.Filter.Disciplines.Contains(id)) found.Add(new UsageDto("ShareLink", l.Id.Value, l.Label, "filter.disciplines"));
        }

        return found;
    }
}
