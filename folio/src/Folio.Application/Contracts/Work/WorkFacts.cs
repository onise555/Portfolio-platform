using Folio.Domain.Common;
using Folio.Domain.Work.Facets;

namespace Folio.Application.Contracts;

/// <summary>
/// The three short facts a card may say about a piece without a second request: "Unity · Web,
/// Windows · 15 minutes", "Short film · 11 min", ".NET, Angular, SQLite · Sole engineer".
///
/// <para>UI-PLAN §6.6. A card knew which facets a piece had and nothing of what they held, so
/// it could say "Code, Game · 2026" and no more. The facts are chosen here, on the server, from
/// the facets in the order the owner attached them, and capped at three: a card is a card.
/// Technology ids become names through the lookup the caller supplies, because the list query
/// already has the page's technologies in hand and the projection must not reach for them.</para>
/// </summary>
public static class WorkFacts
{
    public const int Max = 3;

    public static IReadOnlyList<string> Describe(IReadOnlyList<WorkFacet> facets, Func<TechnologyId, string?> technologyName)
    {
        var facts = new List<string>(Max);

        foreach (var facet in facets)
        {
            foreach (var fact in Of(facet, technologyName))
            {
                if (fact is { Length: > 0 } && !facts.Contains(fact, StringComparer.Ordinal))
                    facts.Add(fact);
                if (facts.Count == Max) return facts;
            }
        }

        return facts;
    }

    private static IEnumerable<string?> Of(WorkFacet facet, Func<TechnologyId, string?> technologyName) => facet switch
    {
        CodeFacet c => new[]
        {
            Join(c.TechStack.Select(technologyName).Where(n => !string.IsNullOrWhiteSpace(n)).Take(3)!),
            c.MyRole,
        },
        GameFacet g => new[]
        {
            string.IsNullOrWhiteSpace(g.EngineVersion) ? g.Engine : $"{g.Engine} {g.EngineVersion}",
            Join(g.Platforms.Take(3).Select(Words)),
            g.Playtime ?? Words(g.Status),
        },
        FilmFacet f => new[]
        {
            Words(f.Format),
            f.Duration is { } d ? Minutes(d) : null,
            f.Client?.Name,
        },
        SequenceFacet q => new[] { Count(q.Panels.Count, "panel") },
        GalleryFacet l => new[] { Count(l.Items.Count, "image") },
        BoardsFacet b => new[] { Count(b.Boards.Count(x => x.IsPublic && x.Items.Count > 0), "board") },
        DesignFacet d => new[] { d.Client?.Name, d.Deliverables.FirstOrDefault() },
        ProvenanceFacet v => new[] { Count(v.Steps.Count, "generation step") },
        _ => Array.Empty<string?>(),
    };

    private static string? Join(IEnumerable<string> parts)
    {
        var list = parts.ToList();
        return list.Count == 0 ? null : string.Join(", ", list);
    }

    private static string Count(int n, string noun) => n == 1 ? $"1 {noun}" : $"{n} {noun}s";

    /// <summary>"11 min" below the hour, "1 h 20 min" above; a trailer of forty seconds says "40 s".</summary>
    private static string Minutes(TimeSpan d) => d switch
    {
        { TotalSeconds: < 60 } => $"{(int)d.TotalSeconds} s",
        { TotalMinutes: < 60 } => $"{(int)Math.Round(d.TotalMinutes)} min",
        _ => d.Minutes == 0 ? $"{(int)d.TotalHours} h" : $"{(int)d.TotalHours} h {d.Minutes} min",
    };

    /// <summary>An enum name as words: ShortFilm → "Short film", EarlyAccess → "Early access".</summary>
    private static string Words<T>(T value) where T : struct, Enum
    {
        var name = value.ToString();
        var chars = new List<char>(name.Length + 4);
        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            if (i > 0 && char.IsUpper(c))
            {
                chars.Add(' ');
                chars.Add(char.ToLowerInvariant(c));
            }
            else chars.Add(c);
        }
        return new string(chars.ToArray());
    }
}
