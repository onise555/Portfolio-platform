namespace Folio.Domain.Work.Facets;

/// <summary>
/// One discipline-specific view of a work item.
///
/// <para>This replaces the TPH hierarchy, where an item was a <c>SoftwareProject</c> or a
/// <c>MediaProduction</c> or a <c>DesignWork</c> and could never be two of them. That "or" was
/// the wrong shape: a Unity game is source code and a playable build, and an AI short film is
/// a film, a shot sequence and a record of which model made which frame. Under TPH each of
/// those had to be filed as one thing and the rest thrown away.</para>
///
/// <para>A facet is additive instead. An item carries as many as it earns, at most one of each
/// kind, and each facet answers the question its own audience asks. That is also what lets one
/// discipline lead to another: the same item appears under Engineering because it has a
/// <c>CodeFacet</c> and under Games because it has a <c>GameFacet</c>, without being duplicated.</para>
/// </summary>
public abstract record WorkFacet
{
    public abstract FacetKind Kind { get; }
}

public enum FacetKind { Code, Game, Film, Sequence, Gallery, Design, Provenance, Boards }
