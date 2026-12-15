namespace Corefinity.Application.Common.Errors;

/// <summary>A use case referenced an object that does not exist (or is not in the given project).</summary>
public sealed class NotFoundException : Exception
{
    public NotFoundException()
    {
    }

    public NotFoundException(string message)
        : base(message)
    {
    }

    public NotFoundException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public static NotFoundException For(string what, object id) => new($"{what} '{id}' was not found.");
}
