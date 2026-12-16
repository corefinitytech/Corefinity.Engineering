using Corefinity.Domain.EngineeringEntities;
using Corefinity.Domain.Models;
using Corefinity.Domain.Projects;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Corefinity.Infrastructure.Persistence.Configurations;

internal sealed class RevitModelConfiguration : IEntityTypeConfiguration<RevitModel>
{
    public void Configure(EntityTypeBuilder<RevitModel> builder)
    {
        builder.ToTable("RevitModels");
        builder.HasKey(m => m.Id);
        builder.Property(m => m.Id).ValueGeneratedNever();
        builder.HasOne<Project>().WithMany().HasForeignKey(m => m.ProjectId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(m => new { m.ProjectId, m.DocumentCreationGuid }).IsUnique();
        builder.Property(m => m.Title).HasMaxLength(RevitModel.TitleMaxLength).IsRequired();
        builder.Property(m => m.PathName).HasMaxLength(RevitModel.PathMaxLength);
        // LatestSnapshotId is a plain column: a foreign key here would make RevitModel and ModelSnapshot depend on each other.
    }
}

internal sealed class ModelSnapshotConfiguration : IEntityTypeConfiguration<ModelSnapshot>
{
    public void Configure(EntityTypeBuilder<ModelSnapshot> builder)
    {
        builder.ToTable("ModelSnapshots");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.HasOne<Project>().WithMany().HasForeignKey(s => s.ProjectId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<RevitModel>().WithMany().HasForeignKey(s => s.RevitModelId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(s => new { s.ProjectId, s.PackageId }).IsUnique();
        builder.Property(s => s.ContentHash).HasMaxLength(64).IsFixedLength().IsRequired();
        builder.Property(s => s.ImportedBy).HasMaxLength(ModelSnapshot.ImportedByMaxLength).IsRequired();
        builder.Property(s => s.HostVersion).HasMaxLength(ModelSnapshot.HostMaxLength).IsRequired();
        builder.Property(s => s.ModelTitle).HasMaxLength(RevitModel.TitleMaxLength).IsRequired();
        builder.Property(s => s.ModelPathName).HasMaxLength(RevitModel.PathMaxLength);
        builder.Property(s => s.Categories).HasMaxLength(ModelSnapshot.CategoriesMaxLength).IsRequired();
        builder.HasMany(s => s.Elements).WithOne().HasForeignKey(e => e.ModelSnapshotId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(s => s.Elements).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class SnapshotElementConfiguration : IEntityTypeConfiguration<SnapshotElement>
{
    public void Configure(EntityTypeBuilder<SnapshotElement> builder)
    {
        builder.ToTable("SnapshotElements");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.HasIndex(e => new { e.ModelSnapshotId, e.UniqueId }).IsUnique();
        builder.Property(e => e.UniqueId).HasMaxLength(SnapshotElement.UniqueIdMaxLength).IsRequired();
        builder.Property(e => e.Category).HasMaxLength(SnapshotElement.NameMaxLength).IsRequired();
        builder.Property(e => e.FamilyName).HasMaxLength(SnapshotElement.NameMaxLength);
        builder.Property(e => e.TypeName).HasMaxLength(SnapshotElement.NameMaxLength);
        builder.Property(e => e.Mark).HasMaxLength(SnapshotElement.NameMaxLength);
        builder.Property(e => e.NormalizedMark).HasMaxLength(EntityTag.MaxLength);
        builder.OwnsMany(e => e.Parameters, parameter =>
        {
            parameter.ToTable("SnapshotParameters");
            parameter.WithOwner().HasForeignKey("SnapshotElementId");
            parameter.Property(p => p.Name).HasMaxLength(SnapshotElement.NameMaxLength);
            parameter.HasKey("SnapshotElementId", nameof(SnapshotParameter.Name));
            parameter.Property(p => p.Value).HasMaxLength(SnapshotParameter.ValueMaxLength);
            parameter.Ignore(p => p.IsWritableText);
        });
        builder.Navigation(e => e.Parameters).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class ModelReferenceConfiguration : IEntityTypeConfiguration<ModelReference>
{
    public void Configure(EntityTypeBuilder<ModelReference> builder)
    {
        builder.ToTable("ModelReferences");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.HasOne<Project>().WithMany().HasForeignKey(r => r.ProjectId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<EngineeringEntity>().WithMany().HasForeignKey(r => r.EngineeringEntityId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<RevitModel>().WithMany().HasForeignKey(r => r.RevitModelId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ModelSnapshot>().WithMany().HasForeignKey(r => r.LastCheckedSnapshotId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(r => r.ElementUniqueId).HasMaxLength(SnapshotElement.UniqueIdMaxLength).IsRequired();
        builder.Property(r => r.LinkedBy).HasMaxLength(ModelReference.ByMaxLength).IsRequired();
        builder.Property(r => r.UnlinkedBy).HasMaxLength(ModelReference.ByMaxLength);
        builder.Ignore(r => r.IsLinked);
        // One live link per entity per model, and per element per model.
        builder.HasIndex(r => new { r.RevitModelId, r.EngineeringEntityId }).IsUnique().HasFilter("\"Status\" <> 'Unlinked'");
        builder.HasIndex(r => new { r.RevitModelId, r.ElementUniqueId }).IsUnique().HasFilter("\"Status\" <> 'Unlinked'");
    }
}
