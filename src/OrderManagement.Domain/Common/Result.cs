using System.Diagnostics.CodeAnalysis;

namespace OrderManagement.Domain.Common;

/// <summary>Outcome of an operation that can fail in an expected way. Exceptions are kept for the unexpected.</summary>
public class Result
{
    private static readonly Result SuccessInstance = new(null);

    protected Result(Error? error) => Error = error;

    public Error? Error { get; }

    [MemberNotNullWhen(false, nameof(Error))]
    public bool IsSuccess => Error is null;

    public static Result Success() => SuccessInstance;

    public static Result<T> Success<T>(T value) => new(value);

    public static Result Failure(Error error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return new Result(error);
    }

    public static Result<T> Failure<T>(Error error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return new Result<T>(error);
    }
}

/// <summary>Outcome carrying a value on success. Create it through <see cref="Result"/> or the implicit conversions.</summary>
public sealed class Result<T> : Result
{
    private readonly T? _value;

    internal Result(T value)
        : base(null) => _value = value;

    internal Result(Error error)
        : base(error) => _value = default;

    /// <summary>The value. Reading it from a failed result is a programming error.</summary>
    public T Value => IsSuccess
        ? _value!
        : throw new InvalidOperationException($"A failed result has no value (error '{Error.Code}').");

    public static implicit operator Result<T>(T value) => new(value);

    public static implicit operator Result<T>(Error error) => Failure<T>(error);
}
