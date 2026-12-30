using System.Linq.Expressions;
using Hasana.Application.Filtering;
using Hasana.Application.Refusals;
using Hasana.Domain.Extensions;
using Hasana.Domain.Projects;
using Hasana.Domain.Search;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Filtering;

internal sealed class FieldFilters(HasanaDbContext db) : IFieldFilters
{
    public Expression<Func<TaskItem, bool>> Choice(FilterCondition condition, FilterRun run)
    {
        List<long> ids = run.IdsOf(condition);
        bool isAny = condition.Operator == FilterOperator.IsNotEmpty;
        switch (condition.Field)
        {
            case FilterField.Assignee:
                return task => task.AssigneeId != null && (isAny || ids.Contains(task.AssigneeId.Value));
            case FilterField.AssigneeTeam:
                return task => task.AssigneeTeamId != null && (isAny || ids.Contains(task.AssigneeTeamId.Value));
            case FilterField.Requester:
                return task => task.RequesterId != null && (isAny || ids.Contains(task.RequesterId.Value));
            case FilterField.Follower:
                return task => task.Followers.Any(follower => isAny || ids.Contains(follower.PersonId));
            case FilterField.Reviewer:
                return task => task.Review != null && task.Review.Deliverables.Any(deliverable => deliverable.Reviewers.Any(reviewer => isAny || ids.Contains(reviewer.PersonId)));
            case FilterField.Intake:
                return TaskItem.IS_IN_INTAKE.And(task => isAny || ids.Contains(task.AssigneeTeamId!.Value));
            case FilterField.Project:
                return isAny ? AnywhereIn(Homes(run)) : Listed(Homes(run).Where(home => ids.Contains(home.ProjectId)));
            case FilterField.Section:
                return isAny ? AnywhereIn(Homes(run).Where(home => home.SectionId != null)) : Listed(Homes(run).Where(home => home.SectionId != null && ids.Contains(home.SectionId.Value)));
            case FilterField.Tag:
                return Tagged(new WantedIds(ids, isAny), run);
            case FilterField.RelatedTo:
                return RelatedTo(new WantedIds(ids, isAny), run);
            case FilterField.Form:
                return FilledIn(new WantedIds(ids, isAny));
            default:
                throw new RefusedException(Refusal.InvalidFilter);
        }
    }

    public Expression<Func<TaskItem, bool>>? CustomField(FilterCondition condition, FilterRun run)
    {
        if (string.IsNullOrWhiteSpace(condition.CustomName) || condition.CustomKind is not { } kind)
            return null;

        string name = condition.CustomName.ToLowerInvariant();
        IQueryable<long> projects = Projects(run);
        IQueryable<TaskFieldValue> values = db.TaskFieldValues.Where(value =>
            !value.CustomField.IsOffList && value.CustomField.Kind == kind && value.CustomField.Name.ToLower() == name && projects.Contains(value.CustomField.ProjectId)
            && (db.TaskHomes.Any(home => home.TaskId == value.TaskId && home.ProjectId == value.CustomField.ProjectId)
                || db.TaskAncestors.Any(above => above.TaskId == value.TaskId && db.TaskHomes.Any(home => home.TaskId == above.AncestorId && home.ProjectId == value.CustomField.ProjectId))));
        if (Valued(values, new ConditionExpressions.DateTest(condition, run.Calendar)) is not { } passing)
            return null;

        return task => passing.Any(value => value.TaskId == task.Id);
    }

    private static IQueryable<TaskFieldValue>? Valued(IQueryable<TaskFieldValue> values, ConditionExpressions.DateTest test)
    {
        FilterCondition condition = test.Condition;
        CustomFieldKind kind = condition.CustomKind!.Value;
        if (kind == CustomFieldKind.Date)
            return ConditionExpressions.Dated(test, ConditionExpressions.Days<TaskFieldValue>(value => value.Date)) is { } dated ? values.Where(dated) : null;

        if (condition.Operator == FilterOperator.IsNotEmpty)
        {
            return kind switch
            {
                CustomFieldKind.Number => values.Where(value => value.Number != null),
                CustomFieldKind.Duration => values.Where(value => value.Seconds != null),
                CustomFieldKind.Dropdown => values.Where(value => value.OptionId != null),
                _ => values.Where(value => value.Text != null && value.Text != ""),
            };
        }

        if (kind == CustomFieldKind.Dropdown)
        {
            List<string> options = condition.Values.Select(option => option.ToLowerInvariant()).ToList();
            return values.Where(value => value.Option != null && options.Contains(value.Option.Name.ToLower()));
        }

        if (kind == CustomFieldKind.Number)
        {
            if (condition.Number() is not { } number)
                return null;

            return condition.Operator switch
            {
                FilterOperator.AtLeast => values.Where(value => value.Number >= number),
                FilterOperator.AtMost => values.Where(value => value.Number <= number),
                _ => values.Where(value => value.Number == number),
            };
        }

        if (kind == CustomFieldKind.Duration)
        {
            if (condition.Number() is not { } seconds)
                return null;

            return condition.Operator switch
            {
                FilterOperator.AtLeast => values.Where(value => value.Seconds >= seconds),
                FilterOperator.AtMost => values.Where(value => value.Seconds <= seconds),
                _ => values.Where(value => value.Seconds == seconds),
            };
        }

        IReadOnlyList<SearchTerm> terms = SearchFolding.Terms(condition.Values[0]);
        return terms.Count == 0 ? null : values.MatchingAll(value => value.SearchText, terms);
    }

    /// <summary>The ids of the projects a condition may read: the one the page shows, else every readable one.</summary>
    private IQueryable<long> Projects(FilterRun run)
    {
        IQueryable<long> readable = run.Readers.Aggregate<ReadScope, IQueryable<Project>>(db.Projects, (projects, reader) => projects.Where(reader.Projects)).Select(project => project.Id);
        return run.ProjectId is { } projectId ? readable.Where(id => id == projectId) : readable;
    }

    private IQueryable<TaskHome> Homes(FilterRun run)
    {
        IQueryable<long> projects = Projects(run);
        return db.TaskHomes.Where(home => projects.Contains(home.ProjectId));
    }

    /// <summary>The tasks of <paramref name="homes" /> and their subtasks at any depth.</summary>
    private Expression<Func<TaskItem, bool>> Listed(IQueryable<TaskHome> homes)
    {
        IQueryable<long> ids = db.TaskIdsReadThrough(homes);
        return task => ids.Contains(task.Id);
    }

    /// <summary>The same tasks as <see cref="Listed" />, each asked about alone.</summary>
    private Expression<Func<TaskItem, bool>> AnywhereIn(IQueryable<TaskHome> homes) =>
        task => homes.Any(home => home.TaskId == task.Id) || db.TaskAncestors.Any(above => above.TaskId == task.Id && homes.Any(home => home.TaskId == above.AncestorId));

    /// <summary>The tasks showing one of the tags: one a readable project that lists the task lists too.</summary>
    private Expression<Func<TaskItem, bool>> Tagged(WantedIds wanted, FilterRun run)
    {
        (IReadOnlyList<long> tagIds, bool isAny) = wanted;
        IQueryable<TaskTag> tags = db.TagsShownThrough(Homes(run)).Where(tagged => isAny || tagIds.Contains(tagged.TagId));
        return task => tags.Any(tagged => tagged.TaskId == task.Id);
    }

    /// <summary>The tasks related to one of the tasks, or to any task, that every reader may read.</summary>
    private Expression<Func<TaskItem, bool>> RelatedTo(WantedIds wanted, FilterRun run)
    {
        (IReadOnlyList<long> relatedIds, bool isAny) = wanted;
        IQueryable<TaskItem> readable = run.Readers.Aggregate<ReadScope, IQueryable<TaskItem>>(db.Tasks, (tasks, reader) => tasks.Where(reader.Tasks));
        IQueryable<RelatedTask> links = db.RelatedTasks.Where(link => (isAny || relatedIds.Contains(link.RelatedId)) && readable.Any(related => related.Id == link.RelatedId));
        return task => links.Any(link => link.TaskId == task.Id);
    }

    /// <summary>The tasks one of the Forms, or any Form, made or was filled in on.</summary>
    private Expression<Func<TaskItem, bool>> FilledIn(WantedIds wanted)
    {
        (IReadOnlyList<long> formIds, bool isAny) = wanted;
        IQueryable<long> ids = db.FilledForms.Where(filled => isAny || formIds.Contains(filled.FormId)).Select(filled => filled.TaskId);
        return task => ids.Contains(task.Id);
    }

    /// <summary>The ids a condition asks for, or any id at all.</summary>
    private readonly record struct WantedIds(IReadOnlyList<long> Ids, bool IsAny);
}
