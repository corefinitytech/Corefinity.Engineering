using Corefinity.Domain.Conflicts;
using Corefinity.Domain.EngineeringEntities;
using Corefinity.Domain.Observations;
using Corefinity.Domain.Projects;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Corefinity.Infrastructure.Persistence.Configurations;

internal sealed class ConflictConfiguration : IEntityTypeConfiguration<Conflict>
{
    public void Configure(EntityTypeBuilder<Conflict> builder)
    {
        builder.ToTable("Conflicts");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.HasOne<Project>().WithMany().HasForeignKey(c => c.ProjectId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(c => c.EntityTag)
            .HasConversion(tag => tag.Value, value => EntityTag.Create(value))
            .HasMaxLength(EntityTag.MaxLength)
            .IsRequired();
        builder.Property(c => c.NormalizedTag).HasMaxLength(EntityTag.MaxLength).IsRequired();
        builder.Property(c => c.AttributeKey)
            .HasConversion(key => key.Value, value => AttributeKey.Create(value))
            .HasMaxLength(AttributeKey.MaxLength)
            .IsRequired();
        builder.HasIndex(c => new { c.ProjectId, c.Status });
        // At most one open conflict per attribute of an item.
        builder.HasIndex(c => new { c.ProjectId, c.NormalizedTag, c.AttributeKey })
            .IsUnique()
            .HasFilter("\"Status\" = 'Open'");
        builder.HasOne<Interpretation>().WithMany().HasForeignKey(c => c.ConfirmedInterpretationId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(c => c.ResolvedBy).HasMaxLength(Conflict.ReviewerMaxLength);
        builder.Property(c => c.Note).HasMaxLength(Conflict.NoteMaxLength);
        builder.Property(c => c.NoteBy).HasMaxLength(Conflict.ReviewerMaxLength);

        builder.OwnsMany(c => c.Members, member =>
        {
            member.ToTable("ConflictInterpretations");
            member.WithOwner().HasForeignKey("ConflictId");
            member.HasKey("ConflictId", nameof(ConflictMember.InterpretationId));
            member.HasOne<Interpretation>().WithMany().HasForeignKey(m => m.InterpretationId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Navigation(c => c.Members).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Ignore(c => c.InterpretationIds);
    }
}
