using System.Globalization;

using Corefinity.Domain.Common;

namespace Corefinity.Domain.Sources;

/// <summary>A paragraph in a word-processing document (DOCX), located by order and by its heading path.</summary>
public sealed class DocumentParagraphReference : SourceReference
{
    public const int HeadingPathMaxLength = 1000;

    private DocumentParagraphReference(
        SourceReferenceId id,
        ProjectId projectId,
        DocumentRevisionId documentRevisionId,
        string extractedText,
        int paragraphNumber,
        string? headingPath,
        bool isHeading)
        : base(id, projectId, documentRevisionId, extractedText, KeyFor(paragraphNumber))
    {
        ParagraphNumber = paragraphNumber;
        HeadingPath = headingPath;
        IsHeading = isHeading;
    }

    /// <summary>1-based position among the body paragraphs of the document, outside tables.</summary>
    public int ParagraphNumber { get; private set; }

    /// <summary>The enclosing headings, outermost first, joined with " › ". Null before the first heading.</summary>
    public string? HeadingPath { get; private set; }

    public bool IsHeading { get; private set; }

    public static DocumentParagraphReference Create(
        ProjectId projectId,
        DocumentRevisionId documentRevisionId,
        int paragraphNumber,
        string? headingPath,
        bool isHeading,
        string? extractedText) =>
        new(
            SourceReferenceId.New(),
            projectId,
            documentRevisionId,
            ValidateText(extractedText),
            Guard.Positive(paragraphNumber, "Paragraph number"),
            Guard.OptionalText(headingPath, "Heading path", HeadingPathMaxLength),
            isHeading);

    /// <summary>The <see cref="SourceReference.LocationKey"/> of a paragraph: <c>P12</c>.</summary>
    public static string KeyFor(int paragraphNumber) => "P" + paragraphNumber.ToString(CultureInfo.InvariantCulture);

    public override string Describe() =>
        HeadingPath is null ? $"Paragraph {ParagraphNumber}" : $"{HeadingPath}, paragraph {ParagraphNumber}";
}
