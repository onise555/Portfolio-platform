using Folio.Domain.Assistant;
using Folio.Domain.Common;

namespace Folio.Application.Abstractions;

/// <summary>
/// What the assistant says back, and - on the owner's face only - what it wants to do about it.
///
/// <para>A proposal is returned rather than performed. SPEC 16.1 draws the line at anything
/// outward-facing, and a responder that could act directly would make that line a matter of the
/// model's good behaviour rather than of the system's shape.</para>
/// </summary>
public sealed record AssistantReply(string Text, AssistantProposal? Proposal = null);

public sealed record AssistantProposal(string Tool, string Arguments);

/// <summary>
/// The port the model sits behind. Kept deliberately narrow: the conversation aggregate owns who
/// may speak, what is remembered and what stops for confirmation, so a different responder -
/// retrieval today, a language model later - changes the prose and none of the rules.
/// </summary>
public interface IAssistantResponder
{
    Task<Result<AssistantReply>> Respond(Conversation conversation, string message, CancellationToken ct);
}
