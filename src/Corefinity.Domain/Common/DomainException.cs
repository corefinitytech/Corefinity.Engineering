namespace Corefinity.Domain.Common;

/// <summary>
/// Raised when an operation would violate a domain invariant.
/// Domain rules throw this type (rather than framework exceptions) so callers can distinguish
/// a rejected business action from an infrastructure or programming failure.
/// </summary>
public class DomainException : Exception
{
    public DomainException()
    {
    }

    public DomainException(string message)
        : base(message)
    {
    }

    public DomainException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
