
namespace Folio.Domain.Feedbacks;

/// <summary>
/// How a record arrived. <see cref="Assistant"/> is SPEC 3.3's handoff: the visitor said it to the
/// assistant and the assistant wrote it down, which the owner should be able to tell apart from
/// a form they filled in.
/// </summary>
public enum FeedbackSource { Visitor, Imported, Assistant }
