using Corefinity.Domain.Audit;
using Corefinity.Domain.Common;
using Corefinity.Domain.Conflicts;
using Corefinity.Domain.Documents;
using Corefinity.Domain.EngineeringEntities;
using Corefinity.Domain.HvacBuild;
using Corefinity.Domain.Models;
using Corefinity.Domain.Observations;
using Corefinity.Domain.Operations;
using Corefinity.Domain.Projects;
using Corefinity.Domain.Reviews;
using Corefinity.Domain.Sources;
using Corefinity.Infrastructure.Persistence.Conversions;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Corefinity.Infrastructure.Persistence;

/// <summary>
/// The EF Core unit of work for the Corefinity model. Provider-specific choices live here and in the
/// configurations; the domain has no knowledge of EF Core.
/// </summary>
public sealed class CorefinityDbContext(DbContextOptions<CorefinityDbContext> options) : DbContext(options)
{
    public DbSet<Project> Projects => Set<Project>();

    public DbSet<Document> Documents => Set<Document>();

    public DbSet<DocumentRevision> DocumentRevisions => Set<DocumentRevision>();

    public DbSet<SourceReference> SourceReferences => Set<SourceReference>();

    public DbSet<EngineeringEntity> EngineeringEntities => Set<EngineeringEntity>();

    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();

    public DbSet<ContractImport> ContractImports => Set<ContractImport>();

    public DbSet<Observation> Observations => Set<Observation>();

    public DbSet<Interpretation> Interpretations => Set<Interpretation>();

    public DbSet<Conflict> Conflicts => Set<Conflict>();

    public DbSet<RevitModel> RevitModels => Set<RevitModel>();

    public DbSet<ModelSnapshot> ModelSnapshots => Set<ModelSnapshot>();

    public DbSet<ModelReference> ModelReferences => Set<ModelReference>();

    public DbSet<ParameterMapping> ParameterMappings => Set<ParameterMapping>();

    public DbSet<ReviewMark> ReviewMarks => Set<ReviewMark>();

    public DbSet<BuildRule> BuildRules => Set<BuildRule>();

    public DbSet<BuildPlan> BuildPlans => Set<BuildPlan>();

    public DbSet<ModelCatalogRecord> ModelCatalogs => Set<ModelCatalogRecord>();

    public DbSet<DesignBasis> DesignBases => Set<DesignBasis>();

    public DbSet<ModelOperation> ModelOperations => Set<ModelOperation>();

    public DbSet<ExecutionRecord> ExecutionRecords => Set<ExecutionRecord>();

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        PersistenceGuards.RejectForbiddenChanges(ChangeTracker);
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        PersistenceGuards.RejectForbiddenChanges(ChangeTracker);
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CorefinityDbContext).Assembly);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        ArgumentNullException.ThrowIfNull(configurationBuilder);

        // Every strongly typed id in the domain is stored as a Guid.
        foreach (var idType in typeof(IStronglyTypedId<>).Assembly.GetTypes().Where(IsStronglyTypedId))
        {
            configurationBuilder.Properties(idType).HaveConversion(typeof(StronglyTypedIdConverter<>).MakeGenericType(idType));
        }

        // Enums are stored by name: readable in the database and stable if members are reordered.
        configurationBuilder.Properties<Enum>().HaveConversion<string>().HaveMaxLength(32);

        // SQLite has no date/time type and cannot order DateTimeOffset text. Store UTC ticks instead.
        // This is the only SQLite-specific mapping; PostgreSQL would use timestamptz natively.
        if (Database.IsSqlite())
        {
            configurationBuilder.Properties<DateTimeOffset>().HaveConversion<DateTimeOffsetToBinaryConverter>();
        }
    }

    private static bool IsStronglyTypedId(Type type) =>
        type.IsValueType && type.GetInterfaces().Any(i => i.IsGenericType
            && i.GetGenericTypeDefinition() == typeof(IStronglyTypedId<>)
            && i.GetGenericArguments()[0] == type);
}

/// <summary>
/// Database-level protection for history that must never be rewritten, independent of how a use case is written.
/// </summary>
internal static class PersistenceGuards
{
    private static readonly HashSet<string> MutableRevisionProperties =
    [
        nameof(DocumentRevision.ProcessingStatus),
        nameof(DocumentRevision.ProcessingMessage),
        nameof(DocumentRevision.ProcessedAtUtc),
    ];

    public static void RejectForbiddenChanges(ChangeTracker changeTracker)
    {
        foreach (var entry in changeTracker.Entries())
        {
            switch (entry.Entity)
            {
                case DocumentRevision revision when entry.State == EntityState.Deleted:
                    throw new InvalidOperationException($"Document revision {revision.Id} cannot be deleted. Revisions are permanent.");
                case DocumentRevision revision when entry.State == EntityState.Modified:
                    var changed = entry.Properties.Where(p => p.IsModified && !MutableRevisionProperties.Contains(p.Metadata.Name)).Select(p => p.Metadata.Name).ToArray();
                    if (changed.Length > 0)
                    {
                        throw new InvalidOperationException($"Document revision {revision.Id} is immutable; attempted to change {string.Join(", ", changed)}.");
                    }

                    break;
                case SourceReference reference when entry.State is EntityState.Modified or EntityState.Deleted:
                    throw new InvalidOperationException($"Source reference {reference.Id} is immutable and cannot be changed or deleted.");
                case ContractImport contractImport when entry.State is EntityState.Modified or EntityState.Deleted:
                    throw new InvalidOperationException($"Contract import {contractImport.Id} is a permanent record and cannot be changed or deleted.");
                case Observation observation when entry.State is EntityState.Modified or EntityState.Deleted:
                    throw new InvalidOperationException($"Observation {observation.Id} is immutable and cannot be changed or deleted.");
                case ModelSnapshot snapshot when entry.State is EntityState.Modified or EntityState.Deleted:
                    throw new InvalidOperationException($"Model snapshot {snapshot.Id} is evidence of model state and cannot be changed or deleted.");
                case SnapshotElement element when entry.State is EntityState.Modified or EntityState.Deleted:
                    throw new InvalidOperationException($"Snapshot element {element.Id} cannot be changed or deleted.");
                case ExecutionRecord record when entry.State is EntityState.Modified or EntityState.Deleted:
                    throw new InvalidOperationException($"Execution record {record.Id} is a permanent record and cannot be changed or deleted.");
                case ModelOperation operation when entry.State == EntityState.Deleted:
                    throw new InvalidOperationException($"Operation {operation.Id} is part of the project history and cannot be deleted.");
                case AuditEvent auditEvent when entry.State is EntityState.Modified or EntityState.Deleted:
                    throw new InvalidOperationException($"Audit event {auditEvent.Id} is append-only and cannot be changed or deleted.");
            }
        }
    }
}
