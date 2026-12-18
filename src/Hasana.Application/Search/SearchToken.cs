namespace Hasana.Application.Search;

/// <summary>An operator and its value found in typed search text, and where the token stands in the text.</summary>
/// <param name="Value">What follows the colon, without quotes; empty while nothing follows it.</param>
/// <param name="Length">How many characters the token takes, quotes included.</param>
public sealed record SearchToken(SearchOperator Operator, string Value, int Start, int Length)
{
    /// <summary>The index after the last character of the token.</summary>
    public int End => Start + Length;
}
