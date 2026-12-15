namespace Corefinity.Domain.Documents;

/// <summary>Where a revision is in content extraction.</summary>
public enum RevisionProcessingStatus
{
    /// <summary>Stored, not yet extracted.</summary>
    Pending = 1,

    /// <summary>Content was extracted; its source references and observations exist.</summary>
    Extracted = 2,

    /// <summary>Extraction ran and failed. The reason is recorded and extraction can be retried.</summary>
    Failed = 3,

    /// <summary>No adapter supports this format. The file is kept, but nothing was extracted.</summary>
    NotSupported = 4,
}
