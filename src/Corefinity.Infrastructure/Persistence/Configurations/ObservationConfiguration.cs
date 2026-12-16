using Corefinity.Domain.Documents;
using Corefinity.Domain.EngineeringEntities;
using Corefinity.Domain.Observations;
using Corefinity.Domain.Projects;
using Corefinity.Domain.Sources;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Corefinity.Infrastructure.Persistence.Configurations;

internal sealed class ContractImportConfiguration : IEntityTypeConfiguration<ContractImport>
{
    public void Configure(EntityTypeBuilder<ContractImport> builder)
    {
        builder.ToTable("ContractImports");
        builder.HasKey(i => i.Id);
        builder.Property(i => i.Id).ValueGeneratedNever();
        builder.HasOne<Project>().WithMany().HasForeignKey(i => i.ProjectId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(i => i.ContractType).HasMaxLength(ContractImport.ContractTypeMaxLength).IsRequired();
        builder.Property(i => i.SchemaVersion).HasMaxLength(ContractImport.SchemaVersionMaxLength);
        builder.Property(i => i.FileName).HasMaxLength(ContractImport.FileNameMaxLength).IsRequired();
        builder.Property(i => i.ContentHash)
            .HasConversion(h => h.Value, v => ContentHash.FromHex(v))
            .HasMaxLength(64)
            .IsRequired();
        builder.Property(i => i.ImportedBy).HasMaxLength(ContractImport.ProducerMaxLength).IsRequired();
        builder.Property(i => i.ProducerName).HasMaxLength(ContractImport.ProducerMaxLength);
        builder.Property(i => i.Message).HasMaxLength(ContractImport.MessageMaxLength).IsRequired();
        builder.HasIndex(i => new { i.ProjectId, i.ImportedAtUtc });

        // An accepted package can be imported once per project; rejected attempts may repeat.
        builder.HasIndex(i => new { i.ProjectId, i.PackageId })
            .IsUnique()
            .HasFilter("\"Status\" = 'Accepted'");
    }
}

internal sealed class ObservationConfiguration : IEntityTypeConfiguration<Observation>
{
    public void Configure(EntityTypeBuilder<Observation> builder)
    {
        builder.ToTable("Observations");
        builder.HasKey(o => o.Id);
        builder.Property(o => o.Id).ValueGeneratedNever();
        builder.HasOne<Project>().WithMany().HasForeignKey(o => o.ProjectId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ContractImport>().WithMany().HasForeignKey(o => o.ContractImportId).OnDelete(DeleteBehavior.Restrict);

        builder.Property(o => o.EntityTag)
            .HasConversion(tag => tag.Value, value => EntityTag.Create(value))
            .HasMaxLength(EntityTag.MaxLength)
            .IsRequired();
        builder.Property(x => x.NormalizedTag).HasMaxLength(EntityTag.MaxLength).IsRequired();
        builder.Property(o => o.AttributeKey)
            .HasConversion(key => key.Value, value => AttributeKey.Create(value))
            .HasMaxLength(AttributeKey.MaxLength)
            .IsRequired();
        builder.HasIndex(o => new { o.ProjectId, o.NormalizedTag, o.AttributeKey });
        builder.Property(o => o.EntityCategory).HasMaxLength(Observation.CategoryMaxLength);
        builder.Property(o => o.EntityTypeName).HasMaxLength(Observation.TypeNameMaxLength);
        builder.Property(o => o.Confidence).HasPrecision(5, 4);
        builder.Property(o => o.Note).HasMaxLength(Observation.NoteMaxLength);
        builder.OwnsOne(o => o.Value, AttributeValueMapping.Configure);
        builder.Navigation(o => o.Value).IsRequired();

        builder.OwnsMany(o => o.Sources, source =>
        {
            source.ToTable("ObservationSources");
            source.WithOwner().HasForeignKey("ObservationId");
            source.HasKey("ObservationId", nameof(ObservationSource.SourceReferenceId));
            source.HasOne<SourceReference>().WithMany().HasForeignKey(s => s.SourceReferenceId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Navigation(o => o.Sources).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Ignore(o => o.SourceReferenceIds);
    }
}

internal sealed class InterpretationConfiguration : IEntityTypeConfiguration<Interpretation>
{
    public void Configure(EntityTypeBuilder<Interpretation> builder)
    {
        builder.ToTable("Interpretations");
        builder.HasKey(i => i.Id);
        builder.Property(i => i.Id).ValueGeneratedNever();
        builder.HasOne<Project>().WithMany().HasForeignKey(i => i.ProjectId).OnDelete(DeleteBehavior.Restrict);

        builder.Property(i => i.EntityTag)
            .HasConversion(tag => tag.Value, value => EntityTag.Create(value))
            .HasMaxLength(EntityTag.MaxLength)
            .IsRequired();
        builder.Property(x => x.NormalizedTag).HasMaxLength(EntityTag.MaxLength).IsRequired();
        builder.Property(i => i.AttributeKey)
            .HasConversion(key => key.Value, value => AttributeKey.Create(value))
            .HasMaxLength(AttributeKey.MaxLength)
            .IsRequired();
        builder.HasIndex(i => new { i.ProjectId, i.NormalizedTag, i.AttributeKey });
        builder.Property(i => i.ReviewedBy).HasMaxLength(Interpretation.ReviewerMaxLength);
        builder.Property(i => i.ReviewComment).HasMaxLength(Interpretation.CommentMaxLength);
        builder.OwnsOne(i => i.ProposedValue, AttributeValueMapping.Configure);
        builder.Navigation(i => i.ProposedValue).IsRequired();

        builder.OwnsMany(i => i.Support, support =>
        {
            support.ToTable("InterpretationObservations");
            support.WithOwner().HasForeignKey("InterpretationId");
            support.HasKey("InterpretationId", nameof(InterpretationSupport.ObservationId));
            support.HasOne<Observation>().WithMany().HasForeignKey(s => s.ObservationId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Navigation(i => i.Support).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Ignore(i => i.ObservationIds);
    }
}

/// <summary>The typed-column mapping of <see cref="AttributeValue"/>, shared by every owner (D-020).</summary>
internal static class AttributeValueMapping
{
    public static void Configure<TOwner>(OwnedNavigationBuilder<TOwner, AttributeValue> value)
        where TOwner : class
    {
        value.Property(v => v.Kind).HasColumnName("ValueKind").IsRequired();
        value.Property(v => v.Text).HasColumnName("TextValue").HasMaxLength(AttributeValue.TextMaxLength);
        value.Property(v => v.Number).HasColumnName("NumberValue").HasPrecision(28, 10);
        value.Property(v => v.Boolean).HasColumnName("BooleanValue");
        value.Property(v => v.Unit).HasColumnName("Unit").HasMaxLength(AttributeValue.UnitMaxLength);
    }
}
