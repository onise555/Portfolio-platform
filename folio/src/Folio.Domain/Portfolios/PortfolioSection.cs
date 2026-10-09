using Folio.Domain.Common;
using Folio.Domain.Composition;
using Folio.Domain.Work;

namespace Folio.Domain.Portfolios;

/// <summary>
/// One band of the portfolio page.
///
/// <para>Identity is <see cref="Kind"/> plus <see cref="Key"/>, not kind alone. Kind alone
/// allowed exactly one Work section, which is the wrong shape for a portfolio serving three
/// practices: the front page needs an Engineering band, a Games band and a Film band, each
/// filtered differently and each with its own title. The key is what tells them apart, in the
/// section list and in the URL fragment that links to one.</para>
///
/// <para>The key is a <see cref="Slug"/> rather than a type of its own. It is addressable text
/// with exactly the rules a slug has, and a second near-identical validator would be one more
/// thing to keep in step for no gain.</para>
/// </summary>
/// <para><see cref="Lens"/> is what makes "sections appear and disappear between Engineer and
/// Client" true rather than a claim. <see cref="IsVisible"/> stays and means something different:
/// it is the owner switching a section off entirely, while the lens decides who sees it when it
/// is on. Null is everyone, which is what most sections are.</para>
///
/// <para><see cref="Faces"/> is the same idea for the portfolio's faces (its professions, by
/// slug): the Home a visitor reads as the AI filmmaker can carry a Film band the Fullstack Home
/// does not (the sheet's "Home · Fullstack"). Empty or null is every face.</para>
public sealed record PortfolioSection(
    SectionKind Kind, Slug Key, int Order, bool IsVisible, string? CustomTitle, WorkFilter Filter,
    LayoutSpec? Layout = null, MotionSpec? Motion = null, StyleSpec? Style = null,
    LensSpec? Lens = null, CardSpec? Card = null, IReadOnlyList<Slug>? Faces = null)
{
    /// <summary>Whether a visitor reading the portfolio as <paramref name="face"/> is shown it, switched on or not.</summary>
    public bool IsOnFace(Slug face) => Faces is not { Count: > 0 } || Faces.Contains(face);
}
