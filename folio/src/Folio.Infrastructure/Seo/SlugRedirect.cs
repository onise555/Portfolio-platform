namespace Folio.Infrastructure.Seo;

/// <summary>
/// One historical address and where it now points. Written by outbox handlers reacting to
/// slug changes, so a link already sitting in someone's inbox keeps resolving.
/// </summary>
public sealed class SlugRedirect
{
    public long Sequence { get; set; }
    public string Kind { get; set; } = string.Empty;      // Portfolio | WorkItem
    public string Scope { get; set; } = string.Empty;      // portfolio slug for work items, empty otherwise
    public string OldSlug { get; set; } = string.Empty;
    public string NewSlug { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
}
