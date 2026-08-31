using Folio.Domain.Common;
using Folio.Domain.Sharing;

namespace Folio.Domain.Composition;

/// <summary>
/// Who a section or a block is for, and how loudly it speaks to them.
///
/// <para>The portfolio has claimed since the first specification that "sections appear and
/// disappear between Engineer and Client", and nothing behind that claim existed:
/// <see cref="AudienceLens"/> lived only on a share link and in the CV query, a section had one
/// <c>IsVisible</c> flag for everyone, and a block had one emphasis. A recruiter and an engineer
/// were shown the same page.</para>
///
/// <para>Two fields, both optional, because most of a page is for everybody. An empty
/// <see cref="VisibleTo"/> means exactly that - visible to all - rather than visible to none: a
/// filter that hid content by default would make adding the feature a way to empty a page.</para>
///
/// <para>Emphasis rather than a second style: the same content reads differently to different
/// readers, and an override that could restyle anything would be a second design system with no
/// tokens behind it.</para>
/// </summary>
public sealed record LensSpec
{
    /// <summary>Visible to everyone, emphasised for no one. What every section starts as.</summary>
    public static readonly LensSpec Everyone = new(Array.Empty<AudienceLens>(), null);

    private LensSpec(IReadOnlyList<AudienceLens> visibleTo, Emphasis? emphasis)
    {
        VisibleTo = visibleTo;
        Emphasis = emphasis;
    }

    /// <summary>The lenses this is shown to. Empty means all of them.</summary>
    public IReadOnlyList<AudienceLens> VisibleTo { get; }

    /// <summary>How it is emphasised when it is shown. Null keeps whatever the element already has.</summary>
    public Emphasis? Emphasis { get; }

    public bool IsUnrestricted => VisibleTo.Count == 0;

    public static Result<LensSpec> Create(
        IReadOnlyList<AudienceLens>? visibleTo = null, Emphasis? emphasis = null)
    {
        var lenses = visibleTo ?? Array.Empty<AudienceLens>();

        if (lenses.Distinct().Count() != lenses.Count)
            return Result<LensSpec>.Fail(new Error("lens.duplicate", "Each lens may be listed once."));

        // None is the absence of a lens, not a fourth audience. Listing it would mean "visible
        // only to a visitor who has not chosen", which is a state to fall back from rather than
        // a group to target - and it is the state most first visits are in.
        if (lenses.Contains(AudienceLens.None))
            return Result<LensSpec>.Fail(new Error("lens.none_listed",
                "None is the absence of a lens; to show something to everyone, list no lenses."));

        return Result<LensSpec>.Ok(new LensSpec(lenses.ToList(), emphasis));
    }

    /// <summary>
    /// Whether this is shown to a visitor reading through a given lens. A visitor who has chosen
    /// nothing sees the unrestricted page, which is the same page a search engine indexes - and
    /// is why the specification keeps one canonical URL rather than one per lens.
    /// </summary>
    public bool IsVisibleTo(AudienceLens lens) =>
        IsUnrestricted || (lens != AudienceLens.None && VisibleTo.Contains(lens));
}
