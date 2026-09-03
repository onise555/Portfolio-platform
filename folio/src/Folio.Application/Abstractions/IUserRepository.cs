using Folio.Domain.Common;
using Folio.Domain.Users;

namespace Folio.Application.Abstractions;

public interface IUserRepository
{
    Task<User?> GetById(UserId id, CancellationToken ct);
    Task<IReadOnlyList<User>> List(CancellationToken ct);
    Task<User?> GetByEmail(string email, CancellationToken ct);
    Task<bool> EmailExists(string email, CancellationToken ct);

    /// <summary>
    /// The account a credential belongs to. Looked up by credential rather than by email because
    /// a discoverable passkey tells the server who it is - the user never types an address.
    /// </summary>
    Task<User?> ByPasskey(byte[] credentialId, CancellationToken ct);

    /// <summary>True once any account exists — the first-run bootstrap gate.</summary>
    Task<bool> Any(CancellationToken ct);
    void Add(User user);
    void Remove(User user);
}
