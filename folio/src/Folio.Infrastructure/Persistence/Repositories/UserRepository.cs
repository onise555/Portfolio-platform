using System.Text.Json;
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
    public async Task<User?> ByPasskey(byte[] credentialId, CancellationToken ct) =>
        (await HoldingPasskey(_db, credentialId, ct)).FirstOrDefault();

    /// <summary>
    /// Every account that holds this credential, for the sign-in above and for the ceremony's
    /// check that a new credential is nobody's yet.
    ///
    /// The passkeys are one converted column (<c>_passkeys</c>, stored as <c>PasskeysJson</c>), so
    /// LINQ cannot reach inside it: the column is read as text by name, the way
    /// VisitTokenScrubber reads its JSON. What is looked for is the id as the serializer wrote it -
    /// quoted, and with the escapes it uses ('+' is stored as +) - so a credential whose
    /// base64 holds a '+' is found too. LIKE ignores case in both databases, so every candidate is
    /// confirmed in memory against the real bytes: a sign-in must not run on "close".
    /// </summary>
    internal static async Task<List<User>> HoldingPasskey(FolioDbContext db, byte[] credentialId, CancellationToken ct)
    {
        var stored = JsonSerializer.Serialize(Convert.ToBase64String(credentialId));
        var pattern = $"%{stored}%";
        var ids = await db.Database
            .SqlQuery<Guid>($"SELECT Id AS Value FROM Users WHERE PasskeysJson LIKE {pattern}")
            .ToListAsync(ct);
        if (ids.Count == 0) return [];

        var keys = ids.Select(id => new UserId(id)).ToList();
        var candidates = await db.Users.Where(u => keys.Contains(u.Id)).ToListAsync(ct);
        return candidates.Where(u => u.FindPasskey(credentialId) is not null).ToList();
    }

    public void Add(User user) => _db.Users.Add(user);
    public void Remove(User user) => _db.Users.Remove(user);
}
