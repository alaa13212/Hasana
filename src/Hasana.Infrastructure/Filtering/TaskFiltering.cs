using System.Linq.Expressions;
using Hasana.Application.Calendar;
using Hasana.Application.Filtering;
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
        FilterRules.EnforceTasks(request.Filter);
        if (request.Filter is null)
            return null;

        await stale.MarkAsync(request.Filter, request.ProjectId, cancellationToken);
        long personId = request.Scope.PersonId;
        List<long> myTeamIds = await db.TeamMemberships.Where(membership => membership.PersonId == personId).Select(membership => membership.TeamId).ToListAsync(cancellationToken);
        FilterRun run = new(request.Scope, request.ProjectId, await calendars.ReadCalendarAsync(clock, cancellationToken), myTeamIds);
        return await ConditionTests.GroupAsync<TaskItem>(request.Filter, condition => CompileConditionAsync(condition, run, cancellationToken));
    }

    /// <summary>The test of one condition that asks something, compared positively.</summary>
    private async Task<Expression<Func<TaskItem, bool>>?> CompileConditionAsync(FilterCondition condition, FilterRun run, CancellationToken cancellationToken)
    {
        ConditionTests.DateTest dated = new(condition, run.Calendar);
        return condition.Field switch
        {
            FilterField.Name or FilterField.Description => Words(condition),
            FilterField.PushCount => Number(condition, task => task.PushCount),
            FilterField.ShiftPushCount => Number(condition, task => task.ShiftPushCount),
            FilterField.RoundCount => Number(condition, computed.LatestRound()),
            FilterField.ReviewWaitDays => Number(condition, computed.WaitedDays(run)),
            FilterField.DueDate => ConditionTests.Dated(dated, ConditionTests.Days<TaskItem>(task => task.DueDate)),
            FilterField.StartDate => ConditionTests.Dated(dated, ConditionTests.Days<TaskItem>(task => task.StartDate)),
            FilterField.OriginalDueDate => ConditionTests.Dated(dated, ConditionTests.Days<TaskItem>(task => task.OriginalDueDate)),
            FilterField.RequestedDate => ConditionTests.Dated(dated, ConditionTests.Days<TaskItem>(task => task.RequestedDate)),
            FilterField.CreatedOn => ConditionTests.Dated(dated, new ConditionTests.DateColumn<TaskItem, DateTimeOffset>(task => task.CreatedAt, run.Calendar.StartOf)),
            FilterField.CompletedOn => ConditionTests.Dated(dated, new ConditionTests.DateColumn<TaskItem, DateTimeOffset>(task => task.ClosedAt, run.Calendar.StartOf)),
            FilterField.Status => Statuses(condition),
            FilterField.DueVersusRequested => Against(condition),
            FilterField.ReviewState => computed.ReviewStates(condition),
            FilterField.WhoMustAct => await computed.WhoMustActAsync(run.PeopleOf(condition), cancellationToken),
            FilterField.Late => ConditionTests.Flag(condition, IsLate(run.Calendar.Today)),
            FilterField.StaleApprovals => ConditionTests.Flag(condition, computed.StaleApprovals()),
            FilterField.Repeats => ConditionTests.Flag<TaskItem>(condition, task => task.Repeat != null),
            FilterField.Blocked => ConditionTests.Flag(condition, TaskWaits.IS_BLOCKED),
            FilterField.Blocking => ConditionTests.Flag(condition, TaskWaits.IS_BLOCKING),
            FilterField.CustomField => fields.CustomField(condition, run),
            _ => fields.Choice(condition, run),
        };
    }

    private Expression<Func<TaskItem, bool>> IsLate(DateOnly today)
    {
        IQueryable<long> late = db.TasksLateOn(today).Select(task => task.Id);
        return task => late.Contains(task.Id);
    }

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
}
