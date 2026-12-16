using Corefinity.Domain.Documents;
using Corefinity.Domain.Projects;
using Corefinity.Domain.Sources;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Corefinity.Infrastructure.Persistence.Configurations;

/// <summary>
/// Table-per-hierarchy: one table with a <c>Kind</c> discriminator. Subclass columns are nullable at the
/// database level but required by each subclass's factory. New formats add a discriminator value and columns.
/// </summary>
internal sealed class SourceReferenceConfiguration : IEntityTypeConfiguration<SourceReference>
{
    public void Configure(EntityTypeBuilder<SourceReference> builder)
    {
        builder.ToTable("SourceReferences");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.ExtractedText).HasMaxLength(SourceReference.ExtractedTextMaxLength).IsRequired();
        builder.HasOne<Project>().WithMany().HasForeignKey(s => s.ProjectId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<DocumentRevision>().WithMany().HasForeignKey(s => s.DocumentRevisionId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(s => s.LocationKey).HasMaxLength(SourceReference.LocationKeyMaxLength).IsRequired();
        // Contract packages cite locations by key; one key identifies one location per revision.
        builder.HasIndex(s => new { s.DocumentRevisionId, s.LocationKey }).IsUnique();

        builder.HasDiscriminator<string>("Kind")
            .HasValue<SpreadsheetCellReference>("spreadsheet-cell")
            .HasValue<DocumentParagraphReference>("document-paragraph")
            .HasValue<DocumentTableCellReference>("document-table-cell");
        builder.Property<string>("Kind").HasMaxLength(32);
    }
}

internal sealed class SpreadsheetCellReferenceConfiguration : IEntityTypeConfiguration<SpreadsheetCellReference>
{
    public void Configure(EntityTypeBuilder<SpreadsheetCellReference> builder)
    {
        builder.Property(s => s.Worksheet).HasMaxLength(SpreadsheetCellReference.WorksheetMaxLength);
        builder.Property(s => s.RowNumber).HasColumnName("RowNumber");
        builder.Property(s => s.ColumnNumber).HasColumnName("ColumnNumber");
        builder.Property(s => s.ColumnHeader).HasColumnName("ColumnHeader").HasMaxLength(SpreadsheetCellReference.ColumnHeaderMaxLength);
        builder.Ignore(s => s.CellAddress);
    }
}

internal sealed class DocumentParagraphReferenceConfiguration : IEntityTypeConfiguration<DocumentParagraphReference>
{
    public void Configure(EntityTypeBuilder<DocumentParagraphReference> builder)
    {
        builder.Property(s => s.ParagraphNumber);
        builder.Property(s => s.HeadingPath).HasColumnName("HeadingPath").HasMaxLength(DocumentParagraphReference.HeadingPathMaxLength);
        builder.Property(s => s.IsHeading);
    }
}

internal sealed class DocumentTableCellReferenceConfiguration : IEntityTypeConfiguration<DocumentTableCellReference>
{
    public void Configure(EntityTypeBuilder<DocumentTableCellReference> builder)
    {
        builder.Property(s => s.TableNumber);
        // Row, column, header and heading columns are shared with the other location kinds.
        builder.Property(s => s.RowNumber).HasColumnName("RowNumber");
        builder.Property(s => s.ColumnNumber).HasColumnName("ColumnNumber");
        builder.Property(s => s.ColumnHeader).HasColumnName("ColumnHeader").HasMaxLength(DocumentTableCellReference.ColumnHeaderMaxLength);
        builder.Property(s => s.HeadingPath).HasColumnName("HeadingPath").HasMaxLength(DocumentTableCellReference.HeadingPathMaxLength);
    }
}
