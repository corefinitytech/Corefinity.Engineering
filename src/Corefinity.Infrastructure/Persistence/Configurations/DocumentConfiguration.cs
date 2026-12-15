using Corefinity.Domain.Documents;
using Corefinity.Domain.Projects;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Corefinity.Infrastructure.Persistence.Configurations;

internal sealed class DocumentConfiguration : IEntityTypeConfiguration<Document>
{
    public void Configure(EntityTypeBuilder<Document> builder)
    {
        builder.ToTable("Documents");
        builder.HasKey(d => d.Id);
        builder.Property(d => d.Id).ValueGeneratedNever();
        builder.Property(d => d.Title).HasMaxLength(Document.TitleMaxLength).IsRequired();
        builder.Property(d => d.Format).IsRequired();
        builder.HasOne<Project>().WithMany().HasForeignKey(d => d.ProjectId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(d => d.ProjectId);

        builder.HasMany(d => d.Revisions).WithOne().HasForeignKey(r => r.DocumentId).OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(d => d.Revisions).UsePropertyAccessMode(PropertyAccessMode.Field).AutoInclude();
        builder.Ignore(d => d.LatestRevision);
    }
}

internal sealed class DocumentRevisionConfiguration : IEntityTypeConfiguration<DocumentRevision>
{
    public void Configure(EntityTypeBuilder<DocumentRevision> builder)
    {
        builder.ToTable("DocumentRevisions");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Number).IsRequired();
        builder.Property(r => r.Label).HasMaxLength(DocumentRevision.LabelMaxLength);
        builder.Property(r => r.OriginalFileName).HasMaxLength(DocumentRevision.FileNameMaxLength).IsRequired();
        builder.Property(r => r.ContentHash)
            .HasConversion(hash => hash.Value, value => ContentHash.FromHex(value))
            .HasMaxLength(ContentHash.Length)
            .IsFixedLength()
            .IsRequired();
        builder.Property(r => r.StorageReference).HasMaxLength(DocumentRevision.StorageReferenceMaxLength).IsRequired();
        builder.Property(r => r.ProcessingMessage).HasMaxLength(DocumentRevision.ProcessingMessageMaxLength);

        // Numbering and content are unique per document: the database backs the domain rule.
        builder.HasIndex(r => new { r.DocumentId, r.Number }).IsUnique();
        builder.HasIndex(r => new { r.DocumentId, r.ContentHash }).IsUnique();
    }
}
