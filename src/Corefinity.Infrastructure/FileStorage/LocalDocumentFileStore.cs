using System.Globalization;
using System.Security.Cryptography;
using System.Text;

using Corefinity.Application.Common.Abstractions;
using Corefinity.Application.Common.Errors;
using Corefinity.Domain.Common;
using Corefinity.Domain.Documents;

using Microsoft.Extensions.Options;

namespace Corefinity.Infrastructure.FileStorage;

/// <summary>
/// Stores imported revisions under <c>&lt;data root&gt;\Projects</c>. Layout:
/// <c>{projectId}/documents/{documentId}/r{NNN}/{sanitised file name}</c>. Every revision gets its own folder,
/// files are written with <see cref="FileMode.CreateNew"/> and made read-only, so nothing is ever overwritten.
/// </summary>
internal sealed class LocalDocumentFileStore(ILocalDataLocation location, IOptions<LocalStorageOptions> options) : IDocumentFileStore
{
    private const int HeaderLength = 8192;
    private const int MaxStoredNameLength = 120;

    public async Task<InspectedFile> InspectAsync(string sourcePath, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(sourcePath) || !Path.IsPathFullyQualified(sourcePath))
        {
            throw new InputFileException("An absolute file path is required.");
        }

        var info = new FileInfo(sourcePath);
        if (!info.Exists)
        {
            throw new InputFileException($"The file '{sourcePath}' does not exist.");
        }

        if (info.Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            throw new InputFileException($"'{info.Name}' is a link, not a regular file. Import the target file instead.");
        }

        var maxBytes = (long)options.Value.MaxImportSizeMegabytes * 1024 * 1024;
        if (info.Length > maxBytes)
        {
            throw new InputFileException($"'{info.Name}' is {info.Length / (1024 * 1024)} MB; the import limit is {options.Value.MaxImportSizeMegabytes} MB.");
        }

        try
        {
            await using var stream = OpenSource(sourcePath);
            var header = new byte[Math.Min(HeaderLength, info.Length)];
            await stream.ReadExactlyAsync(header, cancellationToken).ConfigureAwait(false);
            stream.Position = 0;
            var hash = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
            return new InspectedFile(info.Name, stream.Length, ContentHash.FromHex(Convert.ToHexStringLower(hash)), header);
        }
        catch (IOException ex)
        {
            throw new InputFileException($"'{info.Name}' could not be read: {ex.Message}", ex);
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new InputFileException($"Access to '{info.Name}' was denied.", ex);
        }
    }

    public string CreateStorageReference(ProjectId projectId, DocumentId documentId, int revisionNumber, string fileName) =>
        string.Join('/',
            projectId.Value.ToString("N"),
            "documents",
            documentId.Value.ToString("N"),
            "r" + revisionNumber.ToString("D3", CultureInfo.InvariantCulture),
            SanitizeFileName(fileName));

    public async Task StoreAsync(string sourcePath, string storageReference, ContentHash expectedHash, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(expectedHash);
        var target = Resolve(storageReference);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        var temporary = target + ".importing";

        try
        {
            await using (var source = OpenSource(sourcePath))
            await using (var destination = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                await source.CopyToAsync(destination, cancellationToken).ConfigureAwait(false);
            }

            // The source may have changed between inspection and copy; the stored bytes must be what was validated.
            string actual;
            await using (var copy = File.OpenRead(temporary))
            {
                actual = Convert.ToHexStringLower(await SHA256.HashDataAsync(copy, cancellationToken).ConfigureAwait(false));
            }

            if (!string.Equals(actual, expectedHash.Value, StringComparison.Ordinal))
            {
                throw new InputFileException("The file changed while it was being imported. Close any program editing it and try again.");
            }

            File.Move(temporary, target, overwrite: false);
            File.SetAttributes(target, File.GetAttributes(target) | FileAttributes.ReadOnly);
        }
        finally
        {
            if (File.Exists(temporary))
            {
                File.Delete(temporary);
            }
        }
    }

    public Stream OpenRead(string storageReference) =>
        new FileStream(Resolve(storageReference), FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);

    public void DeleteUncommitted(string storageReference)
    {
        var target = Resolve(storageReference);
        if (File.Exists(target))
        {
            File.SetAttributes(target, FileAttributes.Normal);
            File.Delete(target);
        }
    }

    /// <summary>Maps a storage reference to an absolute path, refusing anything outside the projects folder.</summary>
    internal string Resolve(string storageReference)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(storageReference);
        var root = Path.GetFullPath(location.ProjectsPath) + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(Path.Combine(root, storageReference.Replace('/', Path.DirectorySeparatorChar)));
        return full.StartsWith(root, StringComparison.OrdinalIgnoreCase)
            ? full
            : throw new InvalidOperationException($"Storage reference '{storageReference}' resolves outside the project workspace.");
    }

    /// <summary>Keeps the original name recognisable but safe on any Windows file system.</summary>
    internal static string SanitizeFileName(string fileName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        var invalid = Path.GetInvalidFileNameChars();
        var builder = new StringBuilder(fileName.Length);
        // Not Path.GetFileName: on Windows it also splits at ':' (drive separator) and would drop part of the name.
        foreach (var c in fileName[(fileName.LastIndexOfAny(['/', '\\']) + 1)..])
        {
            builder.Append(invalid.Contains(c) || char.IsControl(c) ? '_' : c);
        }

        var name = builder.ToString().Trim().TrimEnd('.');
        var extension = Path.GetExtension(name);
        var stem = Path.GetFileNameWithoutExtension(name);
        if (stem.Length == 0 || IsReservedDeviceName(stem))
        {
            stem = "file" + (stem.Length == 0 ? string.Empty : "_" + stem);
        }

        if (stem.Length + extension.Length > MaxStoredNameLength)
        {
            stem = stem[..Math.Max(1, MaxStoredNameLength - extension.Length)];
        }

        return stem + extension;
    }

    private static bool IsReservedDeviceName(string stem) =>
        stem.ToUpperInvariant() is "CON" or "PRN" or "AUX" or "NUL"
            or "COM1" or "COM2" or "COM3" or "COM4" or "COM5" or "COM6" or "COM7" or "COM8" or "COM9"
            or "LPT1" or "LPT2" or "LPT3" or "LPT4" or "LPT5" or "LPT6" or "LPT7" or "LPT8" or "LPT9";

    // ReadWrite sharing lets Corefinity read a file that Excel or Word still has open.
    private static FileStream OpenSource(string path) =>
        new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 81920, useAsync: true);
}
