namespace Folio.Infrastructure.Moderation;

/// <summary>
/// The <c>Moderation</c> section. Screening on demand needs only a model; screening every
/// submission as it lands is opted into, because a model deciding what reaches the queue is a
/// policy the owner sets, not a default a deployment inherits.
/// </summary>
public sealed class ModerationOptions
{
    public bool Automatic { get; set; }
}
