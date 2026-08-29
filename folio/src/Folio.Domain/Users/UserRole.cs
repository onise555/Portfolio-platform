namespace Folio.Domain.Users;

/// <summary>
/// Two different kinds of authority, deliberately separated.
///
/// <para><see cref="Administrator"/> runs the instance: accounts, shared taxonomy, the outbox,
/// the audit trail. <see cref="Owner"/> owns portfolios and nothing beyond them.</para>
///
/// <para>Collapsing these into one role works exactly as long as there is one person. The moment
/// a second account exists, every portfolio owner would also be able to edit everyone else's —
/// which is privilege escalation wearing the costume of a convenience.</para>
/// </summary>
public enum UserRole
{
    Administrator,
    Owner,
    Collaborator
}
