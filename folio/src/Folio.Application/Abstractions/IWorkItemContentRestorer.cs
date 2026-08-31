using Folio.Domain.Common;
using Folio.Domain.Work;

namespace Folio.Application.Abstractions;

/// <summary>
/// Puts a stored snapshot payload back onto a work item.
///
/// <para>An abstraction rather than a direct call because the payload's shape is a persistence
/// concern: it reuses the same records the JSON columns use, so a snapshot rehydrates through the
/// same domain factories as a row does. The application layer knows there is a way back and does
/// not know what the bytes look like, which is the dependency rule the guardrails enforce and
/// also the reason the storage format can change without touching a use case.</para>
/// </summary>
public interface IWorkItemContentRestorer
{
    Result Restore(WorkItem item, string payload);
}
