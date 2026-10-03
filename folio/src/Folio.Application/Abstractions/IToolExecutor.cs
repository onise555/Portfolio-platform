using Folio.Domain.Assistant;
using Folio.Domain.Common;

namespace Folio.Application.Abstractions;

/// <summary>What running a tool did: a sentence for the transcript, and a place to go when there is one.</summary>
public sealed record ToolOutcome(string Tool, string Summary, string? Url = null, Guid? Id = null);

/// <summary>
/// Runs a confirmed (or confirmation-free) tool through the ordinary use cases, never through a
/// second path: send_cv is the CV request, leave_message is feedback, a share link is a share
/// link. SPEC §3.3 and §16.3 name the tools; the executor only wires them.
/// </summary>
public interface IToolExecutor
{
    Task<Result<ToolOutcome>> Execute(Conversation conversation, PendingAction action, CancellationToken ct);
}
