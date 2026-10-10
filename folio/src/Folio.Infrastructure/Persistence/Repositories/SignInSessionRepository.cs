using Folio.Application.Abstractions;
using Folio.Domain.Common;
using Folio.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace Folio.Infrastructure.Persistence.Repositories;

public sealed class SignInSessionRepository : ISignInSessionRepository
{
    /// <summary>
    /// More than one person signs in from in a week, by a wide margin. A list longer than this is
    /// a script signing in in a loop, and the screen showing the newest fifty is the useful answer.
    /// </summary>
    private const int ListCap = 50;

    private readonly FolioDbContext _db;

    public SignInSessionRepository(FolioDbContext db) => _db = db;

    public async Task<SignInSession?> GetById(SignInSessionId id, CancellationToken ct) =>
        await _db.SignInSessions.FindAsync(new object?[] { id }, ct);

    public async Task<IReadOnlyList<SignInSession>> ListRecent(
        UserId userId, DateTimeOffset since, CancellationToken ct) =>
        await _db.SignInSessions.AsNoTracking()
            .Where(s => s.UserId == userId && s.EndedAt == null && s.LastSeenAt > since)
            .OrderByDescending(s => s.LastSeenAt)
            .Take(ListCap)
            .ToListAsync(ct);

    public Task<bool> AnySince(UserId userId, DateTimeOffset since, CancellationToken ct) =>
        _db.SignInSessions.AnyAsync(s => s.UserId == userId && s.LastSeenAt > since, ct);

    public Task<bool> KnowsDevice(UserId userId, string deviceDigest, DateTimeOffset since, CancellationToken ct) =>
        _db.SignInSessions.AnyAsync(
            s => s.UserId == userId && s.DeviceDigest == deviceDigest && s.LastSeenAt > since, ct);

    public async Task Touch(SignInSessionId id, DateTimeOffset now, CancellationToken ct) =>
        // Forward only, and decided in the statement: a moment noted before one already written
        // changes nothing, and the row is never loaded to find out.
        await _db.SignInSessions
            .Where(s => s.Id == id && s.LastSeenAt < now)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.LastSeenAt, now), ct);

    public async Task<(SignInSession Session, User Account)?> GetWithAccount(SignInSessionId id, CancellationToken ct)
    {
        // One round trip for both, tracked, on the path every authenticated request takes. The
        // account is then in the context, so the handler's own load of the actor costs nothing -
        // which is what keeps a write inside the five queries ARCHITECTURE 06 allows.
        var found = await _db.SignInSessions
            .Where(s => s.Id == id)
            .Join(_db.Users, s => s.UserId, u => u.Id, (s, u) => new { Session = s, Account = u })
            .FirstOrDefaultAsync(ct);

        return found is null ? null : (found.Session, found.Account);
    }

    public Task<int> EndOnDevice(UserId userId, string deviceDigest, DateTimeOffset at, CancellationToken ct) =>
        _db.SignInSessions
            .Where(s => s.UserId == userId && s.DeviceDigest == deviceDigest && s.EndedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.EndedAt, at), ct);

    public Task<int> Forget(UserId userId, DateTimeOffset? before, CancellationToken ct) =>
        before is { } cutoff
            ? _db.SignInSessions.Where(s => s.UserId == userId && s.LastSeenAt < cutoff).ExecuteDeleteAsync(ct)
            : _db.SignInSessions.Where(s => s.UserId == userId).ExecuteDeleteAsync(ct);

    public void Add(SignInSession session) => _db.SignInSessions.Add(session);
}
