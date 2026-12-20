using System.Linq.Expressions;
using Hasana.Application.Calendar;
using Hasana.Application.Filtering;
using Hasana.Domain.Calendar;
using Hasana.Domain.Extensions;
using Hasana.Domain.Search;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Views;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Filtering;

internal sealed class TaskFiltering(HasanaDbContext db, IWorkingCalendarService calendars, IComputedFilters computed, IFieldFilters fields, IStaleConditions stale, TimeProvider clock) : ITaskFiltering
{
    public async Task<Expression<Func<TaskItem, bool>>?> CompileAsync(FilterRequest request, CancellationToken cancellationToken)
    {
        FilterRules.Enforce(request.Filter);
        if (request.Filter is null)
            return null;

        await stale.MarkAsync(request.Filter, request.ProjectId, cancellationToken);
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

    /// <summary>The test of one condition, which never matches a Milestone when it asks of an Original due date or pushes; null while it still misses its value.</summary>
    private async Task<Expression<Func<TaskItem, bool>>?> CompileConditionAsync(FilterCondition condition, FilterRun run, CancellationToken cancellationToken)
    {
        Expression<Func<TaskItem, bool>>? test = await CompileTestAsync(condition, run, cancellationToken);
        return condition.Field is FilterField.OriginalDueDate or FilterField.PushCount or FilterField.ShiftPushCount ? test?.And(task => !task.IsMilestone) : test;
    }

    /// <summary>The test of one condition on any task; null while it still misses its value.</summary>
    private async Task<Expression<Func<TaskItem, bool>>?> CompileTestAsync(FilterCondition condition, FilterRun run, CancellationToken cancellationToken)
    {
        if (condition.IsUnavailable)
            return null;

        if (condition.Operator is FilterOperator.DoesNotContain or FilterOperator.IsNot or FilterOperator.IsEmpty)
            return (await CompileTestAsync(condition.With(Opposite(condition.Operator)), run, cancellationToken))?.Not();

        if (!FilterFields.IsUnary(condition.Operator) && FilterFields.KindOf(condition) is not (FilterFieldKind.Date or FilterFieldKind.Flag) && condition.Values.Count == 0)
            return null;

        DateTest dated = new(condition, run.Calendar);
        return condition.Field switch
        {
            FilterField.Name or FilterField.Description => Words(condition),
            FilterField.PushCount => Number(condition, task => task.PushCount),
            FilterField.ShiftPushCount => Number(condition, task => task.ShiftPushCount),
            FilterField.RoundCount => Number(condition, computed.LatestRound()),
            FilterField.ReviewWaitDays => Number(condition, computed.WaitedDays(run)),
            FilterField.DueDate => Dated(dated, Days(task => task.DueDate)),
            FilterField.StartDate => Dated(dated, Days(task => task.StartDate)),
            FilterField.OriginalDueDate => Dated(dated, Days(task => task.OriginalDueDate)),
            FilterField.RequestedDate => Dated(dated, Days(task => task.RequestedDate)),
            FilterField.CreatedOn => Dated(dated, new DateColumn<DateTimeOffset>(task => task.CreatedAt, run.Calendar.StartOf)),
            FilterField.CompletedOn => Dated(dated, new DateColumn<DateTimeOffset>(task => task.ClosedAt, run.Calendar.StartOf)),
            FilterField.Status => Statuses(condition),
            FilterField.DueVersusRequested => Against(condition),
            FilterField.ReviewState => computed.ReviewStates(condition),
            FilterField.WhoMustAct => await computed.WhoMustActAsync(run.PeopleOf(condition), cancellationToken),
            FilterField.Late => Flag(condition, IsLate(run.Calendar.Today)),
            FilterField.StaleApprovals => Flag(condition, computed.StaleApprovals()),
            FilterField.Repeats => Flag(condition, task => task.Repeat != null),
            FilterField.Blocked => Flag(condition, TaskWaits.IS_BLOCKED),
            FilterField.Blocking => Flag(condition, TaskWaits.IS_BLOCKING),
            FilterField.Milestone => Flag(condition, task => task.IsMilestone),
            FilterField.CustomField => fields.CustomField(condition, run),
            _ => fields.Choice(condition, run),
        };
    }

    private Expression<Func<TaskItem, bool>> IsLate(DateOnly today)
    {
        IQueryable<long> late = db.TasksLateOn(today).Select(task => task.Id);
        return task => late.Contains(task.Id);
    }

    private static FilterOperator Opposite(FilterOperator negated) => negated switch
    {
        FilterOperator.DoesNotContain => FilterOperator.Contains,
        FilterOperator.IsNot => FilterOperator.Is,
        _ => FilterOperator.IsNotEmpty,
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
        List<WorkStatus> statuses = condition.Named<WorkStatus>();
        return task => statuses.Contains(task.Status);
    }

    private static Expression<Func<TaskItem, bool>> Against(FilterCondition condition)
    {
        List<DueVersusRequested> wanted = condition.Named<DueVersusRequested>();
        bool isAfter = wanted.Contains(DueVersusRequested.DueAfterRequested);
        bool isWithin = wanted.Contains(DueVersusRequested.DueOnOrBeforeRequested);
        bool isUnasked = wanted.Contains(DueVersusRequested.NoRequestedDate);
        return task => (isUnasked && task.RequestedDate == null)
                       || (isAfter && task.RequestedDate != null && task.DueDate != null && task.DueDate > task.RequestedDate)
                       || (isWithin && task.RequestedDate != null && task.DueDate != null && task.DueDate <= task.RequestedDate);
    }

    private static Expression<Func<TaskItem, bool>> Flag(FilterCondition condition, Expression<Func<TaskItem, bool>> isSet) =>
        condition.IsNo ? isSet.Not() : isSet;

    private static DateColumn<DateOnly> Days(Expression<Func<TaskItem, DateOnly?>> value) => new(value, day => day);

    private static Expression<Func<TaskItem, bool>>? Dated<T>(DateTest test, DateColumn<T> column)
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

    private static Expression<Func<TaskItem, bool>> Present<T>(Expression<Func<TaskItem, T?>> field) where T : struct =>
        Expression.Lambda<Func<TaskItem, bool>>(Expression.NotEqual(field.Body, Expression.Constant(null, typeof(T?))), field.Parameters);

    /// <summary>Whether the field stands as asked against the period.</summary>
    private static Expression<Func<TaskItem, bool>> Within<T>(Expression<Func<TaskItem, T?>> field, AskedPeriod<T> asked)
        where T : struct
    {
        Expression start = Expression.Constant(asked.Start, typeof(T?));
        Expression end = Expression.Constant(asked.End, typeof(T?));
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
        return Present(field).And(Expression.Lambda<Func<TaskItem, bool>>(test, field.Parameters));
    }

    /// <summary>The test of a number field; null while the condition misses its number.</summary>
    private static Expression<Func<TaskItem, bool>>? Number(FilterCondition condition, Expression<Func<TaskItem, int>> field)
    {
        if (condition.Number() is not { } number)
            return null;

        Expression value = Expression.Convert(field.Body, typeof(decimal));
        Expression constant = Expression.Constant(number, typeof(decimal));
        Expression test = condition.Operator switch
        {
            FilterOperator.AtLeast => Expression.GreaterThanOrEqual(value, constant),
            FilterOperator.AtMost => Expression.LessThanOrEqual(value, constant),
            _ => Expression.Equal(value, constant),
        };
        return Expression.Lambda<Func<TaskItem, bool>>(test, field.Parameters);
    }

    /// <summary>The time from a start up to, not including, an end, and how a field is to stand against it.</summary>
    private readonly record struct AskedPeriod<T>(FilterOperator Operator, T Start, T End);

    /// <summary>A date field and what its values are at the start of a day.</summary>
    private readonly record struct DateColumn<T>(Expression<Func<TaskItem, T?>> Value, Func<DateOnly, T> StartOf)
        where T : struct;

    /// <summary>A date condition and the calendar it is read on.</summary>
    private readonly record struct DateTest(FilterCondition Condition, WorkingCalendar Calendar);
}
