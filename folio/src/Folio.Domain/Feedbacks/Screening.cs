namespace Folio.Domain.Feedbacks;

/// <summary>What a screening asks for (SPEC §3.5): spam or abuse → reject, clearly fine → publish, unsure → a person.</summary>
public enum ScreeningVerdict { Publish, Reject, Escalate }

/// <summary>
/// What the screening did. Not a fourth moderation status: an escalated item is a pending one
/// with a note, so every queue, count and policy that reads <see cref="ModerationStatus"/> keeps
/// meaning what it meant. The owner's list shows the note and reads the difference.
/// </summary>
public enum ScreeningOutcome { Published, Rejected, Escalated }
