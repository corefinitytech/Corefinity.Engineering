namespace Corefinity.Domain.Common;

/// <summary>Base for entities: identity-based equality on a strongly typed id.</summary>
public abstract class Entity<TId>
    where TId : struct, IStronglyTypedId<TId>
{
    protected Entity(TId id)
    {
        Id = id;
    }

    public TId Id { get; private set; }

    public override bool Equals(object? obj) =>
        obj is Entity<TId> other && other.GetType() == GetType() && other.Id.Equals(Id);

    public override int GetHashCode() => Id.GetHashCode();
}
