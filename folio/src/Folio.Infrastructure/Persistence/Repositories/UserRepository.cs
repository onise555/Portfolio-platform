using Folio.Application.Abstractions;
using Folio.Application.Common;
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

    public Task<User?> GetById(UserId id, CancellationToken ct) =>
        _db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);

    public async Task<IReadOnlyList<User>> List(CancellationToken ct) =>
        await _db.Users.AsNoTracking().OrderBy(u => u.DisplayName).Take(ReferenceDataCap).ToListAsync(ct);

    public Task<User?> GetByEmail(string email, CancellationToken ct)
    {
        var parsed = EmailAddress.Create(email);
        if (parsed.IsFailure) return Task.FromResult<User?>(null);
        return _db.Users.FirstOrDefaultAsync(u => u.Email == parsed.Value, ct);
    }

    public Task<bool> EmailExists(string email, CancellationToken ct)
    {
        var parsed = EmailAddress.Create(email);
        if (parsed.IsFailure) return Task.FromResult(false);
        return _db.Users.AnyAsync(u => u.Email == parsed.Value, ct);
    }

    public Task<bool> Any(CancellationToken ct) => _db.Users.AnyAsync(ct);

    public void Add(User user) => _db.Users.Add(user);
    public void Remove(User user) => _db.Users.Remove(user);
}
