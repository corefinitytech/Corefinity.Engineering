using Corefinity.Domain.Common;
using Corefinity.Domain.Documents;

namespace Corefinity.Application.Common.Abstractions;

/// <summary>Facts about an input file, read once before import.</summary>
/// <param name="FileName">File name without directory.</param>
/// <param name="SizeBytes">Size in bytes.</param>
/// <param name="ContentHash">SHA-256 of the exact bytes.</param>
/// <param name="Header">The first bytes of the file, used to check its content matches its extension.</param>
public sealed record InspectedFile(string FileName, long SizeBytes, ContentHash ContentHash, ReadOnlyMemory<byte> Header);

/// <summary>
/// Keeps Corefinity's own copy of every imported revision inside the project workspace. Originals are never
/// modified or referenced in place, so later edits to the user's file cannot change an imported revision.
/// </summary>
public interface IDocumentFileStore
{
    /// <summary>Validates the source path and reads size, hash and header. Throws <see cref="Errors.InputFileException"/>.</summary>
    Task<InspectedFile> InspectAsync(string sourcePath, CancellationToken cancellationToken);

    /// <summary>The relative storage reference a revision will be stored under. Unique per revision.</summary>
    string CreateStorageReference(ProjectId projectId, DocumentId documentId, int revisionNumber, string fileName);

    /// <summary>Copies the file to its storage reference and verifies the copy has the expected hash. Never overwrites.</summary>
    Task StoreAsync(string sourcePath, string storageReference, ContentHash expectedHash, CancellationToken cancellationToken);

    /// <summary>Opens a stored revision for reading.</summary>
    Stream OpenRead(string storageReference);

    /// <summary>Removes a stored file whose database record was not committed (compensation only).</summary>
    void DeleteUncommitted(string storageReference);
}
