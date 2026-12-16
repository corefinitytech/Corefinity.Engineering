using Corefinity.Domain.Common;
using Corefinity.Domain.Documents;
using Corefinity.Domain.Sources;

namespace Corefinity.Application.Extraction;

public sealed record ExtractionOutcome(
    DocumentRevisionId RevisionId,
    RevisionProcessingStatus Status,
    int TableCount,
    int CellCount,
    int ParagraphCount,
    IReadOnlyList<string> Warnings,
    string? FailureReason);

/// <summary>A source reference flattened for display: where it is and what text was found there.</summary>
public sealed record SourceReferenceView(
    SourceReferenceId Id,
    string Kind,
    string Location,
    string? Container,
    int? Row,
    int? Column,
    string? ColumnHeader,
    string Text)
{
    public static SourceReferenceView From(SourceReference reference) => reference switch
    {
        SpreadsheetCellReference c => new(c.Id, "Cell", c.Describe(), c.Worksheet, c.RowNumber, c.ColumnNumber, c.ColumnHeader, c.ExtractedText),
        DocumentTableCellReference t => new(t.Id, "Table cell", t.Describe(), $"Table {t.TableNumber}", t.RowNumber, t.ColumnNumber, t.ColumnHeader, t.ExtractedText),
        DocumentParagraphReference p => new(p.Id, p.IsHeading ? "Heading" : "Paragraph", p.Describe(), p.HeadingPath, p.ParagraphNumber, null, null, p.ExtractedText),
        null => throw new ArgumentNullException(nameof(reference)),
        _ => new(reference.Id, reference.GetType().Name, reference.Describe(), null, null, null, null, reference.ExtractedText),
    };
}
