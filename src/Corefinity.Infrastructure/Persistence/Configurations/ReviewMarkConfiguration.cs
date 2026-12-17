using Corefinity.Domain.EngineeringEntities;
using Corefinity.Domain.Projects;
using Corefinity.Domain.Reviews;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Corefinity.Infrastructure.Persistence.Configurations;

internal sealed class ReviewMarkConfiguration : IEntityTypeConfiguration<ReviewMark>
{
    public void Configure(EntityTypeBuilder<ReviewMark> builder)
    {
        builder.ToTable("ReviewMarks");
        builder.HasKey(m => m.Id);
        builder.Property(m => m.Id).ValueGeneratedNever();
        builder.HasOne<Project>().WithMany().HasForeignKey(m => m.ProjectId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(m => m.NormalizedTag).HasMaxLength(EntityTag.MaxLength).IsRequired();
        builder.Property(m => m.AttributeKey)
            .HasConversion(key => key.Value, value => AttributeKey.Create(value))
            .HasMaxLength(AttributeKey.MaxLength)
            .IsRequired();
        builder.HasIndex(m => new { m.ProjectId, m.NormalizedTag, m.AttributeKey }).IsUnique();
        builder.Property(m => m.MarkedBy).HasMaxLength(ReviewMark.ByMaxLength).IsRequired();
        builder.Property(m => m.Note).HasMaxLength(ReviewMark.NoteMaxLength);
    }
}
