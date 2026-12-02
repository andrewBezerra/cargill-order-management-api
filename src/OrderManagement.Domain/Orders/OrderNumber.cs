using System.Globalization;
using System.Text.RegularExpressions;
using OrderManagement.Domain.Common;

namespace OrderManagement.Domain.Orders;

/// <summary>Public, human-readable order identifier, such as <c>ORD-10001</c>.</summary>
public readonly partial record struct OrderNumber
{
    public const string Prefix = "ORD-";

    /// <summary>First value of the database sequence, so numbers start with five digits like the contract example.</summary>
    public const long FirstSequenceValue = 10001;

    private OrderNumber(string value) => Value = value;

    public string Value { get; }

    public static OrderNumber FromSequence(long sequenceValue) =>
        sequenceValue >= FirstSequenceValue
            ? new OrderNumber(Prefix + sequenceValue.ToString(CultureInfo.InvariantCulture))
            : throw new DomainException($"Sequence value {sequenceValue} is below {FirstSequenceValue}.");

    /// <summary>Parses consumer input. Returns false for anything that is not <c>ORD-</c> followed by digits.</summary>
    public static bool TryParse(string? value, out OrderNumber orderNumber)
    {
        if (value is not null && Pattern().IsMatch(value))
        {
            orderNumber = new OrderNumber(value);
            return true;
        }

        orderNumber = default;
        return false;
    }

    public override string ToString() => Value;

    [GeneratedRegex(@"^ORD-[0-9]{5,18}\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex Pattern();
}
