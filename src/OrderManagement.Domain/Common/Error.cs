namespace OrderManagement.Domain.Common;

/// <summary>The category of an expected failure. It decides the HTTP status at the edge, never in the core.</summary>
public enum ErrorType
{
    Validation,
    NotFound,
    Conflict,
    Unprocessable,
    Forbidden,
}

/// <summary>An expected business failure, with a stable machine-readable code.</summary>
/// <param name="Code">Stable identifier consumers can switch on, such as <c>order.not_cancellable</c>.</param>
/// <param name="Message">Human-readable explanation, safe to show to API consumers.</param>
/// <param name="Type">The failure category.</param>
public sealed record Error(string Code, string Message, ErrorType Type)
{
    /// <summary>Per-field messages, for validation failures. Empty otherwise.</summary>
    public IReadOnlyDictionary<string, string[]> Fields { get; init; } = new Dictionary<string, string[]>();

    public static Error Validation(string code, string message) => new(code, message, ErrorType.Validation);

    public static Error Validation(IReadOnlyDictionary<string, string[]> fields) =>
        new("request.invalid", "One or more fields are invalid.", ErrorType.Validation) { Fields = fields };

    public static Error NotFound(string code, string message) => new(code, message, ErrorType.NotFound);

    public static Error Conflict(string code, string message) => new(code, message, ErrorType.Conflict);

    public static Error Unprocessable(string code, string message) => new(code, message, ErrorType.Unprocessable);

    public static Error Forbidden(string code, string message) => new(code, message, ErrorType.Forbidden);
}
