using Corefinity.Application.Common.Abstractions;
using Corefinity.Contracts.Revit;

using Microsoft.Extensions.Options;

namespace Corefinity.Infrastructure.Integrations;

/// <summary>Bound from <c>Corefinity:Exchange</c>. Leave RootPath empty to use the folder the Revit add-in watches.</summary>
public sealed class RevitExchangeOptions
{
    public const string SectionName = "Corefinity:Exchange";

    public string? RootPath { get; set; }
}

/// <summary>The exchange folder on the local disk (D-026). Writes are atomic renames; handled responses are moved aside.</summary>
internal sealed class RevitExchangeFolderClient(IOptions<RevitExchangeOptions> options) : IRevitExchange
{
    public string RootPath { get; } = string.IsNullOrWhiteSpace(options.Value.RootPath)
        ? RevitExchangeFolder.DefaultRoot()
        : Path.GetFullPath(Environment.ExpandEnvironmentVariables(options.Value.RootPath));

    private string Outbox => Path.Combine(RootPath, RevitExchangeFolder.ToRevit);

    private string Inbox => Path.Combine(RootPath, RevitExchangeFolder.FromRevit);

    public string Send(string fileName, string json) => RevitExchangeFolder.WriteAtomically(Outbox, Safe(fileName), json);

    public IReadOnlyList<ExchangeFile> ListIncoming()
    {
        if (!Directory.Exists(Inbox))
        {
            return [];
        }

        return
        [
            .. new DirectoryInfo(Inbox).GetFiles("*.json")
                .OrderBy(f => f.LastWriteTimeUtc)
                .ThenBy(f => f.Name, StringComparer.Ordinal)
                .Select(f => new ExchangeFile(f.Name, f.Length, new DateTimeOffset(f.LastWriteTimeUtc, TimeSpan.Zero))),
        ];
    }

    public byte[]? Read(string fileName, int maxBytes)
    {
        var path = Path.Combine(Inbox, Safe(fileName));
        return new FileInfo(path).Length > maxBytes ? null : File.ReadAllBytes(path);
    }

    public void Archive(string fileName, bool rejected)
    {
        var folder = Path.Combine(Inbox, rejected ? "rejected" : "imported");
        Directory.CreateDirectory(folder);
        File.Move(Path.Combine(Inbox, Safe(fileName)), Path.Combine(folder, Safe(fileName)), overwrite: true);
    }

    /// <summary>File names come from our own listing, but never let one escape the folder.</summary>
    private static string Safe(string fileName)
    {
        var name = Path.GetFileName(fileName);
        if (string.IsNullOrEmpty(name) || name != fileName)
        {
            throw new ArgumentException("Exchange file names must not contain folders.", nameof(fileName));
        }

        return name;
    }
}
