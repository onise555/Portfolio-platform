using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace Folio.Infrastructure.Persistence.Repositories;

public sealed class UserRepository : IUserRepository
{
    /// <summary>A hard ceiling on reference reads: bounded by nature, but not by the database.</summary>
    private const int ReferenceDataCap = 500;

    private readonly FolioDbContext _db;

    public UserRepository(FolioDbContext db) => _db = db;

    /// <summary>
    /// <c>FindAsync</c> rather than <c>FirstOrDefaultAsync</c>, because within one request the
    /// same user is often asked for twice: once when the cookie's security stamp is validated and
    /// again when a handler checks the actor is active. The first load tracks the entity and the
    /// second then costs nothing, where a query would have paid for the same row twice.
    /// </summary>
    public async Task<User?> GetById(UserId id, CancellationToken ct) =>
        await _db.Users.FindAsync(new object?[] { id }, ct);

    public async Task<IReadOnlyList<User>> List(CancellationToken ct) =>
        await _db.Users.AsNoTracking().OrderBy(u => u.DisplayName).Take(ReferenceDataCap).ToListAsync(ct);

    public Task<User?> GetByEmail(string email, CancellationToken ct)
    {
        var parsed = EmailAddress.Create(email);
        if (parsed.IsFailure) return Task.FromResult<User?>(null);
        return _db.Users.FirstOrDefaultAsync(u => u.Email == parsed.Value, ct);
    }

    public Task<User?> ByEmailConfirmation(string digest, CancellationToken ct) =>
        string.IsNullOrEmpty(digest)
            ? Task.FromResult<User?>(null)
            : _db.Users.FirstOrDefaultAsync(u => u.EmailConfirmationDigest == digest, ct);

    public Task<bool> EmailExists(string email, CancellationToken ct)
    {
        var parsed = EmailAddress.Create(email);
        if (parsed.IsFailure) return Task.FromResult(false);
        return _db.Users.AnyAsync(u => u.Email == parsed.Value, ct);
    }

    public Task<bool> Any(CancellationToken ct) => _db.Users.AnyAsync(ct);

    /// <summary>
    /// Matched on the base64 of the credential id inside the stored JSON. A LIKE over one column
    /// rather than a join table: a person has a handful of passkeys, the lookup happens once per
    /// sign-in, and a projection table would be a second thing to keep in step for no gain.
    /// </summary>
    public async Task<User?> ByPasskey(byte[] credentialId, CancellationToken ct)
    {
        var encoded = Convert.ToBase64String(credentialId);

        var candidates = await _db.Users
            .Where(u => EF.Property<string>(u, "PasskeysJson").Contains(encoded))
            .ToListAsync(ct);

        // Confirmed in memory against the real bytes: the LIKE above can match a substring that
        // happens to appear inside another credential, and a sign-in must not run on "close".
        return candidates.FirstOrDefault(u => u.FindPasskey(credentialId) is not null);
    }

    public void Add(User user) => _db.Users.Add(user);
    public void Remove(User user) => _db.Users.Remove(user);
}
