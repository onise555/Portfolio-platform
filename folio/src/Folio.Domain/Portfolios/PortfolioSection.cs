using Folio.Domain.Composition;
using Folio.Domain.Work;

namespace Folio.Domain.Portfolios;

public sealed record PortfolioSection(
    SectionKind Kind, int Order, bool IsVisible, string? CustomTitle, WorkKindFilter Filter,
    LayoutSpec? Layout = null, MotionSpec? Motion = null, StyleSpec? Style = null);
