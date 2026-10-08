
namespace Folio.Domain.Users;

/// <summary>
/// Where an account stands.
///
/// <para><see cref="Deleted"/> is the end of the line rather than a third switch position: an
/// erased account keeps its id, because the audit trail, the revision history and the feedback
/// it moderated all name that id, and nothing else about the person survives. Nothing moves an
/// account out of it - <see cref="User.Reactivate"/> asks for <see cref="Suspended"/>.</para>
/// </summary>
public enum UserStatus { Active, Suspended, Deleted }
