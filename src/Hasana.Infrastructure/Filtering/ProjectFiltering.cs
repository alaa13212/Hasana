using System.Linq.Expressions;
using Hasana.Application.Filtering;
using Hasana.Application.Refusals;
using Hasana.Domain.Projects;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Filtering;

internal sealed class ProjectFiltering(HasanaDbContext db, IFilterRuns runs) : IProjectFiltering
{
    public async Task<Expression<Func<Project, bool>>?> CompileAsync(FilterRequest request, CancellationToken cancellationToken)
    {
        FilterRules.EnforceProjects(request.Filter);
        if (request.Filter is null)
            return null;

        FilterRun run = await runs.StartAsync(request with { ProjectId = null }, cancellationToken);
        return await ConditionExpressions.GroupAsync<Project>(request.Filter, condition => Task.FromResult(CompileCondition(condition, run)));
    }

    /// <summary>The test of one condition that asks something, compared positively.</summary>
    private Expression<Func<Project, bool>>? CompileCondition(FilterCondition condition, FilterRun run)
    {
        ConditionExpressions.DateTest dated = new(condition, run.Calendar);
        return condition.Field switch
        {
            FilterField.ProjectKind => Kinds(condition),
            FilterField.ProjectTeam => OwnedBy(run.IdsOf(condition)),
            FilterField.ProjectStartDate => ConditionExpressions.Dated(dated, ConditionExpressions.Days<Project>(project => project.StartDate)),
            FilterField.TargetFinish => ConditionExpressions.Dated(dated, ConditionExpressions.Days<Project>(project => project.TargetFinish)),
            FilterField.ProjectLate => ConditionExpressions.Flag(condition, Project.LateOn(run.Calendar.Today)),
            FilterField.ProjectCompleted => ConditionExpressions.Flag(condition, Project.Completed),
            FilterField.ProjectStatus => Statuses(condition),
            FilterField.ProjectOwner => Owners(condition, run),
            FilterField.ProjectName => ConditionExpressions.Worded(condition, new ConditionExpressions.WordColumn<Project>(project => project.Name, project => project.SearchText)),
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

    /// <summary>The projects whose status is one of the values, or, for any value, that have one.</summary>
    private Expression<Func<Project, bool>> Statuses(FilterCondition condition)
    {
        IQueryable<StatusUpdate> givingStatus = db.StatusUpdates.GivingStatus();
        if (condition.Operator == FilterOperator.IsNotEmpty)
            return project => givingStatus.Any(update => update.ProjectId == project.Id);

        List<StatusUpdateValue> values = condition.Named<StatusUpdateValue>();
        return project => givingStatus.Any(update => update.ProjectId == project.Id && values.Contains(update.Value));
    }
}
