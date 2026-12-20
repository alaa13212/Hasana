using System.Linq.Expressions;
using Hasana.Application.Calendar;
using Hasana.Application.Filtering;
using Hasana.Application.Refusals;
using Hasana.Domain.Projects;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Views;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Filtering;

internal sealed class ProjectFiltering(HasanaDbContext db, IWorkingCalendarService calendars, IStaleConditions stale, TimeProvider clock) : IProjectFiltering
{
    public async Task<Expression<Func<Project, bool>>?> CompileAsync(FilterRequest request, CancellationToken cancellationToken)
    {
        FilterRules.Enforce(request.Filter);
        if (request.Filter is null)
            return null;

        if (request.Filter.Of != FilterOf.Projects)
            throw new RefusedException(Refusal.InvalidFilter);

        await stale.MarkAsync(request.Filter, null, cancellationToken);
        long personId = request.Scope.PersonId;
        List<long> myTeamIds = await db.TeamMemberships.Where(membership => membership.PersonId == personId).Select(membership => membership.TeamId).ToListAsync(cancellationToken);
        FilterRun run = new(request.Scope, null, await calendars.ReadCalendarAsync(clock, cancellationToken), myTeamIds);
        return await ConditionTests.GroupAsync<Project>(request.Filter, condition => Task.FromResult(CompileCondition(condition, run)));
    }

    /// <summary>The test of one condition that asks something, compared positively.</summary>
    private Expression<Func<Project, bool>>? CompileCondition(FilterCondition condition, FilterRun run)
    {
        ConditionTests.DateTest dated = new(condition, run.Calendar);
        return condition.Field switch
        {
            FilterField.ProjectKind => Kinds(condition),
            FilterField.ProjectTeam => OwnedBy(run.IdsOf(condition)),
            FilterField.ProjectStartDate => ConditionTests.Dated(dated, ConditionTests.Days<Project>(project => project.StartDate)),
            FilterField.TargetFinish => ConditionTests.Dated(dated, ConditionTests.Days<Project>(project => project.TargetFinish)),
            FilterField.ProjectLate => ConditionTests.Flag(condition, Project.LateOn(run.Calendar.Today)),
            FilterField.ProjectCompleted => ConditionTests.Flag<Project>(condition, project => project.CompletedAt != null),
            FilterField.ProjectStatus => Statuses(condition),
            FilterField.ProjectOwner => Owners(condition, run),
            _ => throw new RefusedException(Refusal.InvalidFilter),
        };
    }

    private static Expression<Func<Project, bool>> Kinds(FilterCondition condition)
    {
        List<ProjectKind> kinds = condition.Named<ProjectKind>();
        return project => kinds.Contains(project.Kind);
    }

    private static Expression<Func<Project, bool>> OwnedBy(List<long> teamIds) => project => teamIds.Contains(project.TeamId);

    /// <summary>The projects whose Project owner is one of the people, or, for anyone, that have one.</summary>
    private static Expression<Func<Project, bool>> Owners(FilterCondition condition, FilterRun run)
    {
        bool isAny = condition.Operator == FilterOperator.IsNotEmpty;
        List<long> ids = isAny ? [] : run.PeopleOf(condition);
        return project => project.OwnerId != null && (isAny || ids.Contains(project.OwnerId.Value));
    }

    /// <summary>The projects whose latest Status update has one of the values, or, for any value, that have one.</summary>
    private Expression<Func<Project, bool>> Statuses(FilterCondition condition)
    {
        IQueryable<StatusUpdate> updates = db.StatusUpdates;
        if (condition.Operator == FilterOperator.IsNotEmpty)
            return project => updates.Any(update => update.ProjectId == project.Id);

        List<StatusUpdateValue?> values = condition.Named<StatusUpdateValue>().Select(value => (StatusUpdateValue?)value).ToList();
        return project => values.Contains(updates.Where(update => update.ProjectId == project.Id)
            .OrderByDescending(update => update.PostedAt).ThenByDescending(update => update.Id)
            .Select(update => (StatusUpdateValue?)update.Value)
            .FirstOrDefault());
    }
}
