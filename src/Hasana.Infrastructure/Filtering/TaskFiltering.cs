using System.Globalization;
using System.Linq.Expressions;
using Hasana.Application.Calendar;
using Hasana.Application.Filtering;
using Hasana.Domain.Calendar;
using Hasana.Domain.Extensions;
using Hasana.Domain.Search;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Filtering;

internal sealed class TaskFiltering(HasanaDbContext db, IWorkingCalendarService calendars, IComputedFilters computed, IFieldFilters fields, TimeProvider clock) : ITaskFiltering
{
    public async Task<Expression<Func<TaskItem, bool>>?> CompileAsync(FilterRequest request, CancellationToken cancellationToken)
    {
        FilterRules.Enforce(request.Filter);
        if (request.Filter is null)
            return null;

        long personId = request.Scope.PersonId;
        List<long> myTeamIds = await db.TeamMemberships.Where(membership => membership.PersonId == personId).Select(membership => membership.TeamId).ToListAsync(cancellationToken);
        FilterRun run = new(request.Scope, request.ProjectId, await calendars.ReadCalendarAsync(clock, cancellationToken), myTeamIds);
        return await CompileGroupAsync(request.Filter, run, cancellationToken);
    }

    private async Task<Expression<Func<TaskItem, bool>>?> CompileGroupAsync(FilterGroup group, FilterRun run, CancellationToken cancellationToken)
    {
        List<Expression<Func<TaskItem, bool>>> parts = new();
        foreach (FilterCondition condition in group.Conditions)
        {
            if (await CompileConditionAsync(condition, run, cancellationToken) is { } part)
                parts.Add(part);
        }

        foreach (FilterGroup inner in group.Groups)
        {
            if (await CompileGroupAsync(inner, run, cancellationToken) is { } part)
                parts.Add(part);
        }

        return parts.Count == 0 ? null : parts.Aggregate((all, one) => group.IsAny ? all.Or(one) : all.And(one));
    }

    /// <summary>The test of one condition; null while it still misses its value.</summary>
    private async Task<Expression<Func<TaskItem, bool>>?> CompileConditionAsync(FilterCondition condition, FilterRun run, CancellationToken cancellationToken)
    {
        if (condition.Operator is FilterOperator.DoesNotContain or FilterOperator.IsNot or FilterOperator.IsEmpty)
            return (await CompileConditionAsync(Opposite(condition), run, cancellationToken))?.Not();

        if (!FilterFields.IsUnary(condition.Operator) && FilterFields.KindOf(condition) != FilterFieldKind.Date && condition.Values.Count == 0)
            return null;

        return condition.Field switch
        {
            FilterField.Name or FilterField.Description => Words(condition),
            FilterField.ManualPushCount => Number(condition) is { } count ? Compare(task => task.ManualPushCount, (condition.Operator, (int)count)) : null,
            FilterField.RoundCount or FilterField.ReviewWaitDays => Number(condition) is { } number
                ? await computed.CountAsync(new CountTest(condition.Field, condition.Operator, number), run, cancellationToken)
                : null,
            FilterField.DueDate => Dates((condition, run.Calendar), task => task.DueDate),
            FilterField.OriginalDueDate => Dates((condition, run.Calendar), task => task.OriginalDueDate),
            FilterField.RequestedDate => Dates((condition, run.Calendar), task => task.RequestedDate),
            FilterField.CreatedOn => Moments((condition, run.Calendar), task => task.CreatedAt),
            FilterField.CompletedOn => Moments((condition, run.Calendar), task => task.ClosedAt),
            FilterField.Status => Statuses(condition),
            FilterField.DueVersusRequested => Against(condition),
            FilterField.ReviewState => await computed.ReviewStateAsync(condition.Values, run, cancellationToken),
            FilterField.WhoMustAct => await computed.WhoMustActAsync(run.PeopleOf(condition), cancellationToken),
            FilterField.Late => Flag(condition, IsLate(run.Calendar.Today)),
            FilterField.StaleApprovals => Flag(condition, await computed.StaleApprovalsAsync(run, cancellationToken)),
            FilterField.CustomField => fields.CustomField(condition, run),
            _ => fields.Choice(condition, run),
        };
    }

    private Expression<Func<TaskItem, bool>> IsLate(DateOnly today)
    {
        IQueryable<long> late = db.TasksLateOn(today).Select(task => task.Id);
        return task => late.Contains(task.Id);
    }

    private static FilterCondition Opposite(FilterCondition condition) => new()
    {
        Field = condition.Field,
        Operator = condition.Operator switch
        {
            FilterOperator.DoesNotContain => FilterOperator.Contains,
            FilterOperator.IsNot => FilterOperator.Is,
            _ => FilterOperator.IsNotEmpty,
        },
        CustomName = condition.CustomName,
        CustomKind = condition.CustomKind,
        Values = condition.Values,
        Date = condition.Date,
    };

    private static Expression<Func<TaskItem, bool>>? Words(FilterCondition condition)
    {
        if (condition.Operator == FilterOperator.IsNotEmpty)
            return condition.Field == FilterField.Name ? task => task.Name != "" : task => task.Description != "";

        IReadOnlyList<SearchTerm> terms = SearchFolding.Terms(condition.Values[0]);
        if (terms.Count == 0)
            return null;

        return condition.Field == FilterField.Name
            ? SearchExtensions.MatchesAll<TaskItem>(task => task.NameSearchText, terms)
            : SearchExtensions.MatchesAll<TaskItem>(task => task.SearchText, terms);
    }

    private static Expression<Func<TaskItem, bool>> Statuses(FilterCondition condition)
    {
        List<WorkStatus> statuses = condition.Values.Select(Enum.Parse<WorkStatus>).ToList();
        return task => statuses.Contains(task.Status);
    }

    private static Expression<Func<TaskItem, bool>> Against(FilterCondition condition)
    {
        List<DueVersusRequested> wanted = condition.Values.Select(Enum.Parse<DueVersusRequested>).ToList();
        bool isAfter = wanted.Contains(DueVersusRequested.DueAfterRequested);
        bool isWithin = wanted.Contains(DueVersusRequested.DueOnOrBeforeRequested);
        bool isUnasked = wanted.Contains(DueVersusRequested.NoRequestedDate);
        return task => (isUnasked && task.RequestedDate == null)
                       || (isAfter && task.RequestedDate != null && task.DueDate != null && task.DueDate > task.RequestedDate)
                       || (isWithin && task.RequestedDate != null && task.DueDate != null && task.DueDate <= task.RequestedDate);
    }

    private static Expression<Func<TaskItem, bool>> Flag(FilterCondition condition, Expression<Func<TaskItem, bool>> isSet) =>
        condition.Values[0] == FilterValues.NO ? isSet.Not() : isSet;

    private static decimal? Number(FilterCondition condition) =>
        decimal.TryParse(condition.Values.FirstOrDefault(), NumberStyles.Number, CultureInfo.InvariantCulture, out decimal number)
            ? Math.Clamp(number, int.MinValue, int.MaxValue)
            : null;

    private static Expression<Func<TaskItem, bool>>? Dates((FilterCondition Condition, WorkingCalendar Calendar) test, Expression<Func<TaskItem, DateOnly?>> field)
    {
        (FilterCondition condition, WorkingCalendar calendar) = test;
        if (condition.Operator == FilterOperator.IsNotEmpty)
            return Present(field);

        return condition.Date?.RangeIn(calendar) is { } range
            ? Within(field, (condition.Operator, range.From, DayAfter(range.To)))
            : null;
    }

    private static Expression<Func<TaskItem, bool>>? Moments((FilterCondition Condition, WorkingCalendar Calendar) test, Expression<Func<TaskItem, DateTimeOffset?>> field)
    {
        (FilterCondition condition, WorkingCalendar calendar) = test;
        if (condition.Operator == FilterOperator.IsNotEmpty)
            return Present(field);

        return condition.Date?.RangeIn(calendar) is { } range
            ? Within(field, (condition.Operator, calendar.StartOf(range.From), calendar.StartOf(DayAfter(range.To))))
            : null;
    }

    private static DateOnly DayAfter(DateOnly day) => day < DateOnly.MaxValue ? day.AddDays(1) : day;

    private static Expression<Func<TaskItem, bool>> Present<T>(Expression<Func<TaskItem, T?>> field) where T : struct =>
        Expression.Lambda<Func<TaskItem, bool>>(Expression.NotEqual(field.Body, Expression.Constant(null, typeof(T?))), field.Parameters);

    /// <summary>Whether the field stands as asked against the period from its start up to, not including, its end.</summary>
    private static Expression<Func<TaskItem, bool>> Within<T>(Expression<Func<TaskItem, T?>> field, (FilterOperator Operator, T Start, T End) period)
        where T : struct
    {
        Expression start = Expression.Constant(period.Start, typeof(T?));
        Expression end = Expression.Constant(period.End, typeof(T?));
        Expression notBeforeStart = Expression.GreaterThanOrEqual(field.Body, start);
        Expression beforeEnd = Expression.LessThan(field.Body, end);
        Expression test = period.Operator switch
        {
            FilterOperator.Before => Expression.LessThan(field.Body, start),
            FilterOperator.After => Expression.GreaterThanOrEqual(field.Body, end),
            FilterOperator.OnOrBefore => beforeEnd,
            FilterOperator.OnOrAfter => notBeforeStart,
            _ => Expression.AndAlso(notBeforeStart, beforeEnd),
        };
        return Present(field).And(Expression.Lambda<Func<TaskItem, bool>>(test, field.Parameters));
    }

    private static Expression<Func<TaskItem, bool>> Compare<T>(Expression<Func<TaskItem, T>> field, (FilterOperator Operator, T Value) comparison)
    {
        Expression constant = Expression.Constant(comparison.Value, typeof(T));
        Expression test = comparison.Operator switch
        {
            FilterOperator.AtLeast => Expression.GreaterThanOrEqual(field.Body, constant),
            FilterOperator.AtMost => Expression.LessThanOrEqual(field.Body, constant),
            _ => Expression.Equal(field.Body, constant),
        };
        return Expression.Lambda<Func<TaskItem, bool>>(test, field.Parameters);
    }
}
