using Hasana.Application.Filtering;

namespace Hasana.Infrastructure.Filtering;

/// <summary>A test of a number counted from a task's reviews.</summary>
internal readonly record struct CountTest(FilterField Field, FilterOperator Operator, decimal Value)
{
    /// <summary>Whether <paramref name="count" /> passes.</summary>
    public bool Passes(int count) => Operator switch
    {
        FilterOperator.AtLeast => count >= Value,
        FilterOperator.AtMost => count <= Value,
        _ => count == Value,
    };
}
