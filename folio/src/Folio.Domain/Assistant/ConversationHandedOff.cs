using Folio.Domain.Common;

namespace Folio.Domain.Assistant;

/// <summary>
/// A visitor asked the assistant to reach a person, and the assistant wrote it down.
///
/// <para>SPEC 3.3's last row: "I'll pass this on to Onise" creates a <c>Feedback</c> record. The
/// record is the durable half - it sits in the moderation queue with the visitor's words and
/// whatever they gave to be reached at. This event is the immediate half: SPEC 5 names
/// <c>ChatHandoff</c> among the notification kinds, and until something raised it the owner
/// could route it and would never hear it.</para>
///
/// <para>Raised by the conversation rather than by the feedback, because the conversation is what
/// decided to hand off and what remembers that it did; the feedback is the message it left.</para>
/// </summary>
public sealed record ConversationHandedOff(
    ConversationId ConversationId, PortfolioId PortfolioId, FeedbackId FeedbackId, DateTimeOffset OccurredAt)
    : IDomainEvent;
