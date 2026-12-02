namespace OrderManagement.Domain.Common;

/// <summary>Monetary arithmetic rules. Amounts are <see cref="decimal"/> with two decimal places.</summary>
public static class Money
{
    public const int Scale = 2;

    /// <summary>
    /// Rounds to two places (banker's rounding) and keeps the scale at two, so 150 is carried as 150.00
    /// and serialized exactly like the contract example.
    /// </summary>
    public static decimal Normalize(decimal amount) => decimal.Round(amount, Scale, MidpointRounding.ToEven) + 0.00m;
}
