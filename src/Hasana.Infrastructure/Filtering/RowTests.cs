using System.Linq.Expressions;
using Hasana.Application.Filtering;

namespace Hasana.Infrastructure.Filtering;

/// <summary>
///     How a filter tests rows: <c>Positive</c> tests a condition that asks something, compared positively, and <c>Askable</c> gives the only rows a condition on a field can
///     match, negated or not; null from it lets every row be asked.
/// </summary>
internal sealed record RowTests<TRow>(Func<FilterCondition, Task<Expression<Func<TRow, bool>>?>> Positive, Func<FilterField, Expression<Func<TRow, bool>>?> Askable);
