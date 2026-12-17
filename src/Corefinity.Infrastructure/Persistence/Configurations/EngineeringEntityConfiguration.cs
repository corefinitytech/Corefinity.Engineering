using Corefinity.Domain.EngineeringEntities;
using Corefinity.Domain.Projects;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Corefinity.Infrastructure.Persistence.Configurations;

internal sealed class EngineeringEntityConfiguration : IEntityTypeConfiguration<EngineeringEntity>
{
    public void Configure(EntityTypeBuilder<EngineeringEntity> builder)
    {
        builder.ToTable("EngineeringEntities");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.HasOne<Project>().WithMany().HasForeignKey(e => e.ProjectId).OnDelete(DeleteBehavior.Restrict);

        builder.Property(e => e.Tag)
            .HasConversion(tag => tag.Value, value => EntityTag.Create(value))
            .HasMaxLength(EntityTag.MaxLength)
            .IsRequired();
        builder.Property(e => e.NormalizedTag).HasMaxLength(EntityTag.MaxLength).IsRequired();
        builder.HasIndex(e => new { e.ProjectId, e.NormalizedTag }).IsUnique();

        builder.Property(e => e.Category).HasMaxLength(EngineeringEntity.CategoryMaxLength).IsRequired();
        builder.Property(e => e.TypeName).HasMaxLength(EngineeringEntity.TypeNameMaxLength);
        builder.Property(e => e.Description).HasMaxLength(EngineeringEntity.DescriptionMaxLength);

        // Typed attributes: one row per attribute, one column per value type. No JSON blobs (D-020).
        builder.OwnsMany(e => e.Attributes, attribute =>
        {
            attribute.ToTable("EntityAttributes");
            attribute.WithOwner().HasForeignKey("EngineeringEntityId");
            attribute.Property(a => a.Key)
                .HasConversion(key => key.Value, value => AttributeKey.Create(value))
                .HasMaxLength(AttributeKey.MaxLength);
            attribute.HasKey("EngineeringEntityId", nameof(AttributeEntry.Key));
            attribute.Property(a => a.SetBy).HasMaxLength(AttributeEntry.SetByMaxLength);
            attribute.Property(a => a.Reason).HasMaxLength(AttributeEntry.ReasonMaxLength);
            attribute.Ignore(a => a.IsEngineerValue);
            attribute.OwnsOne(a => a.Value, value =>
            {
                value.Property(v => v.Kind).HasColumnName("ValueKind").IsRequired();
                value.Property(v => v.Text).HasColumnName("TextValue").HasMaxLength(AttributeValue.TextMaxLength);
                value.Property(v => v.Number).HasColumnName("NumberValue").HasPrecision(28, 10);
                value.Property(v => v.Boolean).HasColumnName("BooleanValue");
                value.Property(v => v.Unit).HasColumnName("Unit").HasMaxLength(AttributeValue.UnitMaxLength);
            });
        });
        builder.Navigation(e => e.Attributes).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
