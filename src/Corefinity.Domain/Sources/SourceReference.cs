using Corefinity.Domain.Common;

namespace Corefinity.Domain.Sources;

/// <summary>
/// Points at one location inside one document revision and records the text found there.
/// Every extracted value keeps one of these, so an engineer can always see where it came from.
/// </summary>
/// <remarks>
/// Location shapes differ per format, so each format has a subclass (spreadsheet cell, document paragraph,
/// document table cell). Adding a format adds a subclass, not nullable columns on a shared type.
/// References are immutable: they describe a fixed revision.
/// </remarks>
public abstract class SourceReference : Entity<SourceReferenceId>
{
    public const int ExtractedTextMaxLength = 4000;

    protected SourceReference(SourceReferenceId id, ProjectId projectId, DocumentRevisionId documentRevisionId, string extractedText)
        : base(id)
    {
        ProjectId = projectId;
        DocumentRevisionId = documentRevisionId;
        ExtractedText = extractedText;
    }

    public ProjectId ProjectId { get; private set; }

    public DocumentRevisionId DocumentRevisionId { get; private set; }

    /// <summary>The text exactly as extracted (trimmed of surrounding whitespace only). May be empty for blank cells.</summary>
    public string ExtractedText { get; private set; }

    /// <summary>Human-readable location within the revision, for example <c>Equipment!D12</c>.</summary>
    public abstract string Describe();

    protected static string ValidateText(string? text)
    {
        var value = text?.Trim() ?? string.Empty;
        return value.Length > ExtractedTextMaxLength
            ? throw new DomainException($"Extracted text must be at most {ExtractedTextMaxLength} characters.")
            : value;
    }
}
