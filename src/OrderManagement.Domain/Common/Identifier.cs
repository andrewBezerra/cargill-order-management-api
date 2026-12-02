using System.Text.RegularExpressions;

namespace OrderManagement.Domain.Common;

/// <summary>Shared format rule for the external identifiers the API receives (customer and product codes).</summary>
public static partial class Identifier
{
    public const int MaxLength = 50;

    /// <summary>Letters, digits, '-' and '_', starting with a letter or digit, such as <c>CUST-1001</c>.</summary>
    public static bool IsValid(string? value) =>
        !string.IsNullOrEmpty(value) && value.Length <= MaxLength && Pattern().IsMatch(value);

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9_-]*\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex Pattern();
}
