namespace Folio.Infrastructure.Audit;

/// <summary>
/// Who changed what, and when. Written automatically from the change tracker rather than by
/// each handler: an audit trail that depends on remembering to call it is not an audit trail.
/// </summary>
public sealed class AuditEntry
{
    public long Sequence { get; set; }
    public Guid? ActorId { get; set; }
    public string Action { get; set; } = string.Empty;
    public string EntityType { get; set; } = string.Empty;
    public string EntityId { get; set; } = string.Empty;
    public string? ChangedProperties { get; set; }
    public DateTimeOffset At { get; set; }
}
