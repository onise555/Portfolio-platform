using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.Domain.Work;
using Folio.Infrastructure.Persistence;

namespace Folio.Infrastructure.Content;

public sealed class WorkItemContentRestorer : IWorkItemContentRestorer
{
    /// <summary>
    /// Reading a snapshot can throw, and that is the designed behaviour: the payload rehydrates
    /// through the domain factories, so a stored version that no longer satisfies an invariant is
    /// refused rather than forced back in. Caught here and turned into a Result, because a
    /// rollback failing is an answer a caller should get rather than a crash.
    /// </summary>
    public Result Restore(WorkItem item, string payload)
    {
        WorkItemContent content;

        try
        {
            content = JsonStore.Read<WorkItemContent>(payload);
        }
        catch (Exception e) when (e is InvalidOperationException or System.Text.Json.JsonException)
        {
            return Result.Fail(new Error("snapshot.unreadable",
                "This revision can no longer be restored: it does not satisfy the rules the model has now."));
        }

        return content.RestoreOnto(item);
    }
}
