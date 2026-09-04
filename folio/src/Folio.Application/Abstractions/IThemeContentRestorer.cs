using Folio.Domain.Common;
using Folio.Domain.Presentation;

namespace Folio.Application.Abstractions;

/// <summary>
/// Puts a stored theme back onto its aggregate.
///
/// <para>A port for the same reason the other two restorers are: reading the payload means
/// knowing how it was serialised, and that is infrastructure's business. The application layer
/// knows only that a snapshot can be applied and might refuse.</para>
/// </summary>
public interface IThemeContentRestorer
{
    Result Restore(PresentationProfile profile, string payload);
}
