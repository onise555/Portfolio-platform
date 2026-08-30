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
public sealed record PortfolioSection(
    SectionKind Kind, Slug Key, int Order, bool IsVisible, string? CustomTitle, WorkFilter Filter,
    LayoutSpec? Layout = null, MotionSpec? Motion = null, StyleSpec? Style = null);
