using System.Linq.Expressions;
using Hasana.Application.Filtering;
using Hasana.Domain.Search;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Filtering;

internal sealed class TaskFiltering(HasanaDbContext db, IFilterRuns runs, IComputedFilters computed, IFieldFilters fields) : ITaskFiltering
{
    public async Task<Expression<Func<TaskItem, bool>>?> CompileAsync(FilterRequest request, CancellationToken cancellationToken)
    {
        FilterRules.EnforceTasks(request.Filter);
        if (request.Filter is null)
            return null;

        return await CompileAsync(request.Filter, await runs.StartAsync(request, cancellationToken), cancellationToken);
    }

    public Task<Expression<Func<TaskItem, bool>>?> CompileAsync(FilterGroup filter, FilterRun run, CancellationToken cancellationToken) =>
        ConditionExpressions.GroupAsync(filter, new RowTests<TaskItem>(condition => CompileConditionAsync(condition, run, cancellationToken), Askable));

    /// <summary>The tasks a condition on <paramref name="field" /> can match: never a Milestone when it asks of an Original due date or pushes.</summary>
    private static Expression<Func<TaskItem, bool>>? Askable(FilterField field) =>
        field is FilterField.OriginalDueDate or FilterField.PushCount or FilterField.ShiftPushCount ? task => !task.IsMilestone : null;

    /// <summary>The test of one condition that asks something, compared positively.</summary>
    private async Task<Expression<Func<TaskItem, bool>>?> CompileConditionAsync(FilterCondition condition, FilterRun run, CancellationToken cancellationToken)
    {
        ConditionExpressions.DateTest dated = new(condition, run.Calendar);
        return condition.Field switch
        {
            FilterField.Name or FilterField.Description => Words(condition),
            FilterField.PushCount => Number(condition, task => task.PushCount),
            FilterField.ShiftPushCount => Number(condition, task => task.ShiftPushCount),
            FilterField.RoundCount => Number(condition, computed.LatestRound()),
            FilterField.ReviewWaitDays => Number(condition, computed.WaitedDays(run)),
            FilterField.DueDate => ConditionExpressions.Dated(dated, ConditionExpressions.Days<TaskItem>(task => task.DueDate)),
            FilterField.StartDate => ConditionExpressions.Dated(dated, ConditionExpressions.Days<TaskItem>(task => task.StartDate)),
            FilterField.OriginalDueDate => ConditionExpressions.Dated(dated, ConditionExpressions.Days<TaskItem>(task => task.OriginalDueDate)),
            FilterField.RequestedDate => ConditionExpressions.Dated(dated, ConditionExpressions.Days<TaskItem>(task => task.RequestedDate)),
            FilterField.CreatedOn => ConditionExpressions.Dated(dated, new ConditionExpressions.DateColumn<TaskItem, DateTimeOffset>(task => task.CreatedAt, run.Calendar.StartOf)),
            FilterField.CompletedOn => ConditionExpressions.Dated(dated, new ConditionExpressions.DateColumn<TaskItem, DateTimeOffset>(task => task.ClosedAt, run.Calendar.StartOf)),
            FilterField.Status => Statuses(condition),
            FilterField.DueVersusRequested => Against(condition),
            FilterField.ReviewState => computed.ReviewStates(condition),
            FilterField.ExpectedDeliverables => computed.ExpectedOutcomes(condition),
            FilterField.WhoMustAct => await computed.WhoMustActAsync(run.PeopleOf(condition), cancellationToken),
            FilterField.Late => ConditionExpressions.Flag(condition, db.IsLateOn(run.Calendar.Today)),
            FilterField.StaleApprovals => ConditionExpressions.Flag(condition, computed.StaleApprovals()),
            FilterField.Repeats => ConditionExpressions.Flag<TaskItem>(condition, task => task.Repeat != null),
            FilterField.Blocked => ConditionExpressions.Flag(condition, TaskWaits.IS_BLOCKED),
            FilterField.Blocking => ConditionExpressions.Flag(condition, TaskWaits.IS_BLOCKING),
            FilterField.Milestone => ConditionExpressions.Flag<TaskItem>(condition, task => task.IsMilestone),
            FilterField.Outside => ConditionExpressions.Flag<TaskItem>(condition, task => task.IsOutside),
            FilterField.CustomField => fields.CustomField(condition, run),
            _ => fields.Choice(condition, run),
        };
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
