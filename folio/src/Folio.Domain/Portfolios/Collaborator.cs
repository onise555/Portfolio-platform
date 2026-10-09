using Folio.Domain.Common;

namespace Folio.Domain.Portfolios;

/// <summary>
/// Someone who helps on a portfolio its owner keeps (docs/ROLES.md): they make and edit drafts,
/// and add pictures to the owner's library; the owner publishes. Added by the owner, by account;
/// the account's role is <see cref="Folio.Domain.Users.UserRole.Collaborator"/>, which the
/// application checks when the owner adds them, because the role lives on the user, not here.
/// </summary>
public sealed record Collaborator(UserId User, DateTimeOffset AddedAt);
