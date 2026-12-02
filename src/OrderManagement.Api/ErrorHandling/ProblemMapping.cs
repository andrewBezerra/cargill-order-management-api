using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using OrderManagement.Domain.Common;

namespace OrderManagement.Api.ErrorHandling;

/// <summary>Turns expected failures into RFC 9457 problem responses, with a stable <c>code</c> extension.</summary>
public static class ProblemMapping
{
    public const string CodeExtension = "code";

    public static ProblemHttpResult ToProblem(this Error error)
    {
        ArgumentNullException.ThrowIfNull(error);

        var status = error.Type switch
        {
            ErrorType.Validation => StatusCodes.Status400BadRequest,
            ErrorType.NotFound => StatusCodes.Status404NotFound,
            ErrorType.Conflict => StatusCodes.Status409Conflict,
            ErrorType.Unprocessable => StatusCodes.Status422UnprocessableEntity,
            ErrorType.Forbidden => StatusCodes.Status403Forbidden,
            _ => StatusCodes.Status500InternalServerError,
        };

        ProblemDetails problem = error.Fields.Count > 0
            ? new HttpValidationProblemDetails(error.Fields.ToDictionary(field => ToJsonPath(field.Key), field => field.Value, StringComparer.Ordinal))
            : new ProblemDetails();
        problem.Status = status;
        problem.Title = TitleFor(status);
        problem.Detail = error.Message;
        problem.Extensions[CodeExtension] = error.Code;
        return TypedResults.Problem(problem);
    }

    public static string TitleFor(int status) => status switch
    {
        StatusCodes.Status400BadRequest => "The request is invalid.",
        StatusCodes.Status401Unauthorized => "Authentication is required.",
        StatusCodes.Status403Forbidden => "The request is not allowed.",
        StatusCodes.Status404NotFound => "The resource was not found.",
        StatusCodes.Status409Conflict => "The request conflicts with the current state.",
        StatusCodes.Status422UnprocessableEntity => "The request cannot be processed.",
        StatusCodes.Status429TooManyRequests => "Too many requests.",
        _ => "An unexpected error occurred.",
    };

    /// <summary>Validation keys follow the JSON body: <c>Items[0].ProductId</c> becomes <c>items[0].productId</c>.</summary>
    internal static string ToJsonPath(string propertyPath) =>
        string.Join('.', propertyPath.Split('.').Select(segment => segment.Length == 0 ? segment : char.ToLowerInvariant(segment[0]) + segment[1..]));
}
