
namespace Folio.Domain.Feedbacks;

/// <summary>
/// Where a piece of feedback stands. <see cref="Handled"/> is the private side's end state: a
/// note or a question the owner has dealt with, which is neither published nor rejected because
/// it was never a candidate for the page.
/// </summary>
public enum ModerationStatus { Pending, Published, Rejected, Handled }
