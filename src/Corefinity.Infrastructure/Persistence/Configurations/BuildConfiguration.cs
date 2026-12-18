using Corefinity.Domain.HvacBuild;
using Corefinity.Domain.Models;
using Corefinity.Domain.Projects;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Corefinity.Infrastructure.Persistence.Configurations;

internal sealed class BuildRuleConfiguration : IEntityTypeConfiguration<BuildRule>
{
    public void Configure(EntityTypeBuilder<BuildRule> builder)
    {
        builder.ToTable("BuildRules");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.HasOne<Project>().WithMany().HasForeignKey(r => r.ProjectId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(r => r.Source).HasMaxLength(BuildRule.SourceMaxLength).IsRequired();
        builder.Property(r => r.NormalizedSource).HasMaxLength(BuildRule.SourceMaxLength).IsRequired();
        builder.HasIndex(r => new { r.ProjectId, r.Kind, r.NormalizedSource }).IsUnique();
        builder.Property(r => r.FamilyName).HasMaxLength(BuildRule.NameMaxLength);
        builder.Property(r => r.TypeName).HasMaxLength(BuildRule.NameMaxLength).IsRequired();
        builder.Property(r => r.SystemTypeName).HasMaxLength(BuildRule.NameMaxLength);
        builder.Property(r => r.TagPrefix).HasMaxLength(16);
        builder.Property(r => r.UpdatedBy).HasMaxLength(BuildRule.ByMaxLength).IsRequired();
    }
}

internal sealed class BuildPlanConfiguration : IEntityTypeConfiguration<BuildPlan>
{
    public void Configure(EntityTypeBuilder<BuildPlan> builder)
    {
        builder.ToTable("BuildPlans");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.HasOne<Project>().WithMany().HasForeignKey(p => p.ProjectId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<RevitModel>().WithMany().HasForeignKey(p => p.RevitModelId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(p => p.DrawingName).HasMaxLength(BuildPlan.NameMaxLength).IsRequired();
        builder.Property(p => p.DrawingHash).HasMaxLength(64).IsFixedLength().IsRequired();
        builder.Property(p => p.LevelName).HasMaxLength(BuildRule.NameMaxLength).IsRequired();
        builder.Property(p => p.LevelElevationMm);
        builder.Property(p => p.CreatedBy).HasMaxLength(BuildPlan.ByMaxLength).IsRequired();
        builder.Property(p => p.ApprovedBy).HasMaxLength(BuildPlan.ByMaxLength);
        builder.Property(p => p.ResultMessage).HasMaxLength(BuildPlan.MessageMaxLength);
        builder.HasIndex(p => new { p.ProjectId, p.PackageId });
        builder.OwnsMany(p => p.Items, item =>
        {
            item.ToTable("BuildItems");
            item.WithOwner().HasForeignKey("BuildPlanId");
            item.HasKey("BuildPlanId", nameof(BuildItem.ItemId));
            item.Property(i => i.Tag).HasMaxLength(BuildItem.TagMaxLength);
            item.Property(i => i.Source).HasMaxLength(BuildRule.SourceMaxLength).IsRequired();
            item.Property(i => i.FamilyName).HasMaxLength(BuildRule.NameMaxLength);
            item.Property(i => i.TypeName).HasMaxLength(BuildRule.NameMaxLength).IsRequired();
            item.Property(i => i.SystemTypeName).HasMaxLength(BuildRule.NameMaxLength);
            item.Property(i => i.ElementUniqueId).HasMaxLength(SnapshotElement.UniqueIdMaxLength);
            item.Property(i => i.Message).HasMaxLength(BuildItem.MessageMaxLength);
            item.Ignore(i => i.LengthMm);
        });
        builder.Navigation(p => p.Items).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class ModelCatalogConfiguration : IEntityTypeConfiguration<ModelCatalogRecord>
{
    public void Configure(EntityTypeBuilder<ModelCatalogRecord> builder)
    {
        builder.ToTable("ModelCatalogs");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.HasOne<Project>().WithMany().HasForeignKey(c => c.ProjectId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<RevitModel>().WithMany().HasForeignKey(c => c.RevitModelId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(c => new { c.ProjectId, c.PackageId }).IsUnique();
        builder.Property(c => c.Content).IsRequired();
    }
}

internal sealed class DesignBasisConfiguration : IEntityTypeConfiguration<DesignBasis>
{
    public void Configure(EntityTypeBuilder<DesignBasis> builder)
    {
        builder.ToTable("DesignBases");
        builder.HasKey(b => b.Id);
        builder.Property(b => b.Id).ValueGeneratedNever();
        builder.HasOne<Project>().WithMany().HasForeignKey(b => b.ProjectId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(b => b.ProjectId).IsUnique();
        builder.Property(b => b.Content).IsRequired();
        builder.Property(b => b.UpdatedBy).IsRequired().HasMaxLength(256);
        builder.Property(b => b.Revision).IsConcurrencyToken();
    }
}
