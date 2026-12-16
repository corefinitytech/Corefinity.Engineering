namespace Corefinity.Application.Common.Abstractions;

/// <summary>
/// The controlled exchange folder shared with the Revit add-in (D-026). Implemented in infrastructure on the local
/// file system. The desktop never touches Revit itself: it only writes requests and reads responses.
/// </summary>
public interface IRevitExchange
{
    string RootPath { get; }

    /// <summary>Writes a request for the add-in (atomically) and returns its full path.</summary>
    string Send(string fileName, string json);

    /// <summary>Response files waiting in the outbox, oldest first.</summary>
    IReadOnlyList<ExchangeFile> ListIncoming();

    /// <summary>Reads a response file; null when it is larger than <paramref name="maxBytes"/>.</summary>
    byte[]? Read(string fileName, int maxBytes);

    /// <summary>Moves a handled response out of the way so it is never imported twice.</summary>
    void Archive(string fileName, bool rejected);
}

public sealed record ExchangeFile(string FileName, long Length, DateTimeOffset WrittenAtUtc);
