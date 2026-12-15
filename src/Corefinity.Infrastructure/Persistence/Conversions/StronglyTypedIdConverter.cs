using Corefinity.Domain.Common;

using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Corefinity.Infrastructure.Persistence.Conversions;

/// <summary>Stores a strongly typed id as its <see cref="Guid"/> (TEXT on SQLite, uuid on PostgreSQL).</summary>
internal sealed class StronglyTypedIdConverter<TId>() : ValueConverter<TId, Guid>(id => id.Value, value => Create(value))
    where TId : struct, IStronglyTypedId<TId>
{
    // Expression trees cannot call static abstract interface members directly.
    private static TId Create(Guid value) => TId.From(value);
}
