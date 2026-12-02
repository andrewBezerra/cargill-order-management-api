namespace OrderManagement.Application.Abstractions.Persistence;

/// <summary>Optimistic concurrency check failed: the row changed after it was read.</summary>
public sealed class ConcurrencyConflictException : Exception
{
    public ConcurrencyConflictException()
    {
    }

    public ConcurrencyConflictException(string message)
        : base(message)
    {
    }

    public ConcurrencyConflictException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>A unique constraint rejected a write. <see cref="ConstraintName"/> says which one.</summary>
public sealed class UniqueConstraintViolationException : Exception
{
    public UniqueConstraintViolationException()
    {
    }

    public UniqueConstraintViolationException(string message)
        : base(message)
    {
    }

    public UniqueConstraintViolationException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public UniqueConstraintViolationException(string constraintName, string message, Exception innerException)
        : base(message, innerException) => ConstraintName = constraintName;

    public string? ConstraintName { get; }
}
