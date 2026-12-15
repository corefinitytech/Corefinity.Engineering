namespace Corefinity.Domain.Common;

/// <summary>
/// A strongly typed identifier wrapping a <see cref="Guid"/>.
/// Distinct types per aggregate stop a <c>DocumentId</c> being passed where a <c>ProjectId</c> is expected.
/// </summary>
/// <remarks>
/// New identifiers are version 7 GUIDs (time-ordered), generated in the domain rather than by the database,
/// so an aggregate has its identity before it is persisted and inserts stay index-friendly on any provider.
/// See docs/DECISIONS.md D-018.
/// </remarks>
public interface IStronglyTypedId<TSelf>
    where TSelf : struct, IStronglyTypedId<TSelf>
{
    Guid Value { get; }

    /// <summary>Re-creates an identifier from a stored value. Rejects <see cref="Guid.Empty"/>.</summary>
    static abstract TSelf From(Guid value);
}

/// <summary>Shared guard for identifier construction.</summary>
public static class StronglyTypedId
{
    public static Guid NewValue() => Guid.CreateVersion7();

    public static Guid Require(Guid value, string typeName) =>
        value == Guid.Empty ? throw new DomainException($"{typeName} must not be empty.") : value;
}
