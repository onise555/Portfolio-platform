using Folio.Domain.Common;
using Folio.Domain.Portfolios;

namespace Folio.Infrastructure.Persistence.Json;

public sealed record CvSectionSnap(CvSection Section, bool Visible);

/// <summary>
/// One shaped lens, stored. The column holds a list of these rather than an object keyed by
/// lens, so the migration's default for every portfolio that exists is <c>[]</c> - a value the
/// reader accepts without knowing the property casing the serializer chose.
/// </summary>
public sealed record CvLensSnap(
    CvLens Lens, string? Headline, IReadOnlyList<CvSectionSnap> Sections,
    IReadOnlyList<Guid> Projects, bool AttachPdfToFirstAnswer);

public static class CvSettingsMap
{
    public static List<CvLensSnap> From(CvSettings settings) =>
        settings.Shaped
            .OrderBy(p => p.Key)
            .Select(p => new CvLensSnap(
                p.Key, p.Value.Headline,
                p.Value.Sections.Select(s => new CvSectionSnap(s.Section, s.Visible)).ToList(),
                p.Value.Projects.Select(w => w.Value).ToList(),
                p.Value.AttachPdfToFirstAnswer))
            .ToList();

    /// <summary>
    /// Rebuilt through the factory, so a row written under an older rule is held to the current
    /// one; a lens whose stored shape no longer passes falls back to the default rather than
    /// refusing the whole portfolio.
    /// </summary>
    public static CvSettings To(List<CvLensSnap>? snaps)
    {
        if (snaps is null || snaps.Count == 0) return CvSettings.Default;

        var shaped = new List<KeyValuePair<CvLens, CvLensSettings>>();
        foreach (var snap in snaps)
        {
            var built = CvLensSettings.Create(
                snap.Headline,
                snap.Sections.Select(s => new CvSectionSetting(s.Section, s.Visible)).ToList(),
                snap.Projects.Select(id => new WorkItemId(id)).ToList(),
                snap.AttachPdfToFirstAnswer);
            shaped.Add(new KeyValuePair<CvLens, CvLensSettings>(snap.Lens, built.IsSuccess ? built.Value : CvLensSettings.Default));
        }

        return CvSettings.Of(shaped);
    }
}
