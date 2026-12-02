namespace OrderManagement.Domain.Common;

/// <summary>
/// An invariant was violated. The application layer validates input first, so reaching this
/// means a programming error, not a consumer mistake.
/// </summary>
public sealed class DomainException : Exception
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
