namespace Folio.Infrastructure.Assistant;

/// <summary>
/// The daily cap SPEC §3.4 asks for, in tokens the model reports having used. Past the cap the
/// assistant answers from retrieval alone until the day turns; nothing is refused, it is just
/// plainer. One counter per process: a second instance would have its own cap, which is still
/// a cap.
/// </summary>
public sealed class ModelBudget
{
    private readonly object _gate = new();
    private DateOnly _day;
    private long _used;

    public long UsedToday(DateTimeOffset now)
    {
        lock (_gate)
        {
            Roll(now);
            return _used;
        }
    }

    public bool Allows(DateTimeOffset now, long limit)
    {
        if (limit <= 0) return true;
        lock (_gate)
        {
            Roll(now);
            return _used < limit;
        }
    }

    public void Record(DateTimeOffset now, long tokens)
    {
        if (tokens <= 0) return;
        lock (_gate)
        {
            Roll(now);
            _used += tokens;
        }
    }

    private void Roll(DateTimeOffset now)
    {
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        if (today == _day) return;
        _day = today;
        _used = 0;
    }
}
