namespace Folio.Domain.Common;

public abstract class Entity<TId> where TId : notnull
{
    protected Entity(TId id) => Id = id;

#pragma warning disable CS8618 // EF Core materialization
    protected Entity() { }
#pragma warning restore CS8618

    public TId Id { get; protected set; }

    public override bool Equals(object? obj) =>
        obj is Entity<TId> other && GetType() == other.GetType() && Id.Equals(other.Id);

    public override int GetHashCode() => HashCode.Combine(GetType(), Id);
}
