using Corefinity.Domain.EngineeringEntities;
using Corefinity.Domain.Models;
using Corefinity.Domain.Observations;
using Corefinity.Domain.Operations;
using Corefinity.Domain.Projects;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Corefinity.Infrastructure.Persistence.Configurations;

internal sealed class ParameterMappingConfiguration : IEntityTypeConfiguration<ParameterMapping>
{
    public void Configure(EntityTypeBuilder<ParameterMapping> builder)
    {
        builder.ToTable("ParameterMappings");
        builder.HasKey(m => m.Id);
        builder.Property(m => m.Id).ValueGeneratedNever();
        builder.HasOne<Project>().WithMany().HasForeignKey(m => m.ProjectId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(m => m.AttributeKey)
            .HasConversion(key => key.Value, value => AttributeKey.Create(value))
            .HasMaxLength(AttributeKey.MaxLength)
            .IsRequired();
        builder.HasIndex(m => new { m.ProjectId, m.AttributeKey }).IsUnique();
        builder.Property(m => m.ParameterName).HasMaxLength(ParameterMapping.ParameterNameMaxLength).IsRequired();
        builder.Property(m => m.CreatedBy).HasMaxLength(ParameterMapping.ByMaxLength).IsRequired();
    }
}

internal sealed class ModelOperationConfiguration : IEntityTypeConfiguration<ModelOperation>
{
    public void Configure(EntityTypeBuilder<ModelOperation> builder)
    {
        builder.ToTable("ModelOperations");
        builder.HasKey(o => o.Id);
        builder.Property(o => o.Id).ValueGeneratedNever();
        builder.HasOne<Project>().WithMany().HasForeignKey(o => o.ProjectId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<RevitModel>().WithMany().HasForeignKey(o => o.RevitModelId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ModelSnapshot>().WithMany().HasForeignKey(o => o.PlannedFromSnapshotId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ModelReference>().WithMany().HasForeignKey(o => o.ModelReferenceId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<EngineeringEntity>().WithMany().HasForeignKey(o => o.EngineeringEntityId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Interpretation>().WithMany().HasForeignKey(o => o.BasisInterpretationId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(o => o.EntityTag).HasMaxLength(EntityTag.MaxLength).IsRequired();
        builder.Property(o => o.ElementUniqueId).HasMaxLength(SnapshotElement.UniqueIdMaxLength).IsRequired();
        builder.Property(o => o.ElementMark).HasMaxLength(SnapshotElement.NameMaxLength);
        builder.Property(o => o.AttributeKey)
            .HasConversion(key => key.Value, value => AttributeKey.Create(value))
            .HasMaxLength(AttributeKey.MaxLength)
            .IsRequired();
        builder.Property(o => o.ParameterName).HasMaxLength(ParameterMapping.ParameterNameMaxLength).IsRequired();
        builder.Property(o => o.ExpectedPreviousValue).HasMaxLength(SnapshotParameter.ValueMaxLength);
        builder.Property(o => o.NewValue).HasMaxLength(ModelOperation.ValueMaxLength).IsRequired();
        builder.Property(o => o.SupportingSources).HasMaxLength(ModelOperation.TextMaxLength).IsRequired();
        builder.Property(o => o.Fingerprint).HasMaxLength(64).IsFixedLength().IsRequired();
        builder.Property(o => o.ApprovedFingerprint).HasMaxLength(64).IsFixedLength();
        builder.Property(o => o.CreatedBy).HasMaxLength(ModelOperation.ByMaxLength).IsRequired();
        builder.Property(o => o.ApprovedBy).HasMaxLength(ModelOperation.ByMaxLength);
        builder.Property(o => o.RejectedBy).HasMaxLength(ModelOperation.ByMaxLength);
        builder.Property(o => o.ReviewComment).HasMaxLength(ModelOperation.TextMaxLength);
        builder.Property(o => o.ObservedBefore).HasMaxLength(ModelOperation.TextMaxLength);
        builder.Property(o => o.ObservedAfter).HasMaxLength(ModelOperation.TextMaxLength);
        builder.Property(o => o.Message).HasMaxLength(ModelOperation.TextMaxLength);
        builder.Ignore(o => o.IsOpen);
        builder.HasIndex(o => new { o.ProjectId, o.Status });
        builder.HasIndex(o => new { o.ProjectId, o.PackageId });
    }
}

internal sealed class ExecutionRecordConfiguration : IEntityTypeConfiguration<ExecutionRecord>
{
    public void Configure(EntityTypeBuilder<ExecutionRecord> builder)
    {
        builder.ToTable("ExecutionRecords");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.HasOne<Project>().WithMany().HasForeignKey(e => e.ProjectId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<RevitModel>().WithMany().HasForeignKey(e => e.RevitModelId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(e => new { e.ProjectId, e.ResultPackageId }).IsUnique();
        builder.Property(e => e.Message).HasMaxLength(ExecutionRecord.MessageMaxLength).IsRequired();
        builder.Property(e => e.HostVersion).HasMaxLength(200).IsRequired();
        builder.Property(e => e.ContentHash).HasMaxLength(64).IsFixedLength().IsRequired();
        builder.Property(e => e.ReceivedBy).HasMaxLength(200).IsRequired();
        builder.OwnsMany(e => e.Items, item =>
        {
            item.ToTable("ExecutionItems");
            item.WithOwner().HasForeignKey("ExecutionRecordId");
            item.HasKey("ExecutionRecordId", nameof(ExecutionItem.OperationId));
            item.HasOne<ModelOperation>().WithMany().HasForeignKey(i => i.OperationId).OnDelete(DeleteBehavior.Restrict);
            item.Property(i => i.ValueBefore).HasMaxLength(ModelOperation.TextMaxLength);
            item.Property(i => i.ValueAfter).HasMaxLength(ModelOperation.TextMaxLength);
            item.Property(i => i.Message).HasMaxLength(ModelOperation.TextMaxLength).IsRequired();
        });
        builder.Navigation(e => e.Items).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
