using System.Linq.Expressions;
using Hasana.Application.Filtering;
using Hasana.Domain.Calendar;
using Hasana.Domain.Extensions;

namespace Hasana.Infrastructure.Filtering;

/// <summary>Builds the tests a filter's groups, flags and dates make of any kind of row.</summary>
internal static class ConditionExpressions
{
    /// <summary>
    ///     The test of <paramref name="group" />, each condition still asking something tested by <paramref name="positive" /> and a negated comparison as the opposite of the
    ///     one it negates; null when nothing in it asks anything.
    /// </summary>
    public static Task<Expression<Func<TRow, bool>>?> GroupAsync<TRow>(FilterGroup group, Func<FilterCondition, Task<Expression<Func<TRow, bool>>?>> positive) =>
        GroupAsync(group, new RowTests<TRow>(positive, _ => null));

    /// <summary>Like the other overload, but a condition on a field, negated or not, matches only the rows <see cref="RowTests{TRow}.Askable" /> gives for that field.</summary>
    public static async Task<Expression<Func<TRow, bool>>?> GroupAsync<TRow>(FilterGroup group, RowTests<TRow> tests)
    {
        List<Expression<Func<TRow, bool>>> parts = new();
        foreach (FilterCondition condition in group.Conditions)
        {
            if (await ConditionAsync(condition, tests.Positive) is { } part)
                parts.Add(tests.Askable(condition.Field) is { } asked ? part.And(asked) : part);
        }

        foreach (FilterGroup inner in group.Groups)
        {
            if (await GroupAsync(inner, tests) is { } part)
                parts.Add(part);
        }

        return parts.Count == 0 ? null : parts.Aggregate((all, one) => group.IsAny ? all.Or(one) : all.And(one));
    }

    /// <summary>The test of a yes or no condition, <paramref name="isSet" /> or its opposite.</summary>
    public static Expression<Func<TRow, bool>> Flag<TRow>(FilterCondition condition, Expression<Func<TRow, bool>> isSet) => condition.IsNo ? isSet.Not() : isSet;

    /// <summary>The test of a date condition against <paramref name="column" />; null while it misses its date.</summary>
    public static Expression<Func<TRow, bool>>? Dated<TRow, T>(DateTest test, DateColumn<TRow, T> column)
        where T : struct
    {
        (FilterCondition condition, WorkingCalendar calendar) = test;
        if (condition.Operator == FilterOperator.IsNotEmpty)
            return Present(column.Value);

        if (condition.Date?.RangeIn(calendar) is not { } range)
            return null;

        DateOnly after = range.To < DateOnly.MaxValue ? range.To.AddDays(1) : range.To;
        return Within(column.Value, new AskedPeriod<T>(condition.Operator, column.StartOf(range.From), column.StartOf(after)));
    }

    /// <summary>A date column of days, which start where they are.</summary>
    public static DateColumn<TRow, DateOnly> Days<TRow>(Expression<Func<TRow, DateOnly?>> value) => new(value, day => day);

    /// <summary>The test of one condition; null while it still misses its value.</summary>
    private static async Task<Expression<Func<TRow, bool>>?> ConditionAsync<TRow>(FilterCondition condition, Func<FilterCondition, Task<Expression<Func<TRow, bool>>?>> positive)
    {
        if (condition.IsUnavailable)
            return null;

        if (condition.Operator is FilterOperator.DoesNotContain or FilterOperator.IsNot or FilterOperator.IsEmpty)
            return (await ConditionAsync(condition.With(Opposite(condition.Operator)), positive))?.Not();

        if (!FilterFields.IsUnary(condition.Operator) && FilterFields.KindOf(condition) is not (FilterFieldKind.Date or FilterFieldKind.Flag) && condition.Values.Count == 0)
            return null;

        return await positive(condition);
    }

    private static FilterOperator Opposite(FilterOperator negated) => negated switch
    {
        FilterOperator.DoesNotContain => FilterOperator.Contains,
        FilterOperator.IsNot => FilterOperator.Is,
        _ => FilterOperator.IsNotEmpty,
    };

    private static Expression<Func<TRow, bool>> Present<TRow, T>(Expression<Func<TRow, T?>> field) where T : struct =>
        Expression.Lambda<Func<TRow, bool>>(Expression.NotEqual(field.Body, Expression.Constant(null, typeof(T?))), field.Parameters);

    /// <summary>Whether the field stands as asked against the period.</summary>
    private static Expression<Func<TRow, bool>> Within<TRow, T>(Expression<Func<TRow, T?>> field, AskedPeriod<T> asked)
        where T : struct
    {
        T? startValue = asked.Start;
        T? endValue = asked.End;
        Expression start = ((Expression<Func<T?>>)(() => startValue)).Body;
        Expression end = ((Expression<Func<T?>>)(() => endValue)).Body;
        Expression notBeforeStart = Expression.GreaterThanOrEqual(field.Body, start);
        Expression beforeEnd = Expression.LessThan(field.Body, end);
        Expression test = asked.Operator switch
        {
            FilterOperator.Before => Expression.LessThan(field.Body, start),
            FilterOperator.After => Expression.GreaterThanOrEqual(field.Body, end),
            FilterOperator.OnOrBefore => beforeEnd,
            FilterOperator.OnOrAfter => notBeforeStart,
            _ => Expression.AndAlso(notBeforeStart, beforeEnd),
        };
        return Present(field).And(Expression.Lambda<Func<TRow, bool>>(test, field.Parameters));
    }

    /// <summary>The time from a start up to, not including, an end, and how a field is to stand against it.</summary>
    private readonly record struct AskedPeriod<T>(FilterOperator Operator, T Start, T End);

    /// <summary>A date field of a row and what its values are at the start of a day.</summary>
    public readonly record struct DateColumn<TRow, T>(Expression<Func<TRow, T?>> Value, Func<DateOnly, T> StartOf)
        where T : struct;

    /// <summary>A date condition and the calendar it is read on.</summary>
    public readonly record struct DateTest(FilterCondition Condition, WorkingCalendar Calendar);
}
