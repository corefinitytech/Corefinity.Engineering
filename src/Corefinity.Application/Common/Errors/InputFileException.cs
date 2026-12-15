namespace Corefinity.Application.Common.Errors;

/// <summary>An input file was rejected before import (missing, too large, wrong content for its extension, …).</summary>
public sealed class InputFileException : Exception
{
    public InputFileException()
    {
    }

    public InputFileException(string message)
        : base(message)
    {
    }

    public InputFileException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
