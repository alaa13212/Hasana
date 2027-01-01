using System.Linq.Expressions;
using Hasana.Application.Filtering;
using Hasana.Application.Refusals;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Filtering;

internal sealed class HeldValues(HasanaDbContext db) : IHeldValues
{
    /// <summary>The id a Form the reader may not see named is counted under.</summary>
    private const long UNNAMED = 0;

    public IQueryable<HeldCount<long?>> CountThings(IQueryable<TaskHome> homes, CountedField field)
    {
        FilterRun run = field.Run;
        IQueryable<TaskItem> tasks = homes.Select(home => home.Task);
        return field.On.Field switch
        {
            FilterField.Assignee => Counted(One(tasks, task => task.AssigneeId)),
            FilterField.AssigneeTeam => Counted(One(tasks, task => task.AssigneeTeamId)),
            FilterField.Requester => Counted(One(tasks, task => task.RequesterId)),
            FilterField.Intake => Counted(tasks.SelectTested(TaskItem.IS_IN_INTAKE, (task, isWaiting) => new HeldValue<long?> { TaskId = task.Id, Value = isWaiting ? task.AssigneeTeamId : null })),
            FilterField.Follower => Counted(Several(tasks, db.TaskFollowers.Select(follower => new HeldValue<long?> { TaskId = follower.TaskId, Value = follower.PersonId }))),
            FilterField.Reviewer => Counted(Several(tasks, Reviewers(run))),
            FilterField.Section => CountSections(homes, run),
            FilterField.Tag => Counted(Several(tasks, Tags(run))),
            FilterField.Form => Counted(Several(tasks, Forms(run))),
            _ => throw new RefusedException(Refusal.InvalidFilter),
        };
    }

    public IQueryable<HeldCount<string?>> CountOptions(IQueryable<TaskHome> homes, CountedField field)
    {
        long? projectId = field.Run.ProjectId;
        string name = (field.On.CustomName ?? string.Empty).ToLowerInvariant();
        return Counted(Several(homes.Select(home => home.Task), db.TaskFieldValues
            .Where(value => value.CustomField.ProjectId == projectId && !value.CustomField.IsOffList && value.CustomField.Kind == CustomFieldKind.Dropdown && value.CustomField.Name.ToLower() == name && value.Option != null)
            .Select(value => new HeldValue<string?> { TaskId = value.TaskId, Value = value.Option!.Name.ToLower() })
            .Distinct()));
    }

    private static IQueryable<HeldCount<TValue>> Counted<TValue>(IQueryable<HeldValue<TValue>> held) =>
        held.GroupBy(value => value.Value).Select(group => new HeldCount<TValue> { Value = group.Key, IsAlways = false, Count = group.Count() });

    private static IQueryable<HeldValue<long?>> One(IQueryable<TaskItem> tasks, Expression<Func<TaskItem, long?>> value) =>
        tasks.Select(Expression.Lambda<Func<TaskItem, HeldValue<long?>>>(
            Expression.MemberInit(
                Expression.New(typeof(HeldValue<long?>)),
                Expression.Bind(typeof(HeldValue<long?>).GetProperty(nameof(HeldValue<long?>.TaskId))!, Expression.Property(value.Parameters[0], nameof(TaskItem.Id))),
                Expression.Bind(typeof(HeldValue<long?>).GetProperty(nameof(HeldValue<long?>.Value))!, value.Body)),
            value.Parameters));

    /// <summary>The rows of <paramref name="held" /> that are of <paramref name="tasks" />, and an empty one for each task without any.</summary>
    private static IQueryable<HeldValue<TValue?>> Several<TValue>(IQueryable<TaskItem> tasks, IQueryable<HeldValue<TValue?>> held) =>
        tasks.LeftJoin(held, task => task.Id, value => value.TaskId, (task, value) => new HeldValue<TValue?> { TaskId = task.Id, Value = value == null ? default : value.Value });

    private IQueryable<HeldValue<long?>> Reviewers(FilterRun run) =>
        db.TaskHomes.Where(home => home.ProjectId == run.ProjectId && home.Task.Review != null)
            .SelectMany(home => home.Task.Review!.Deliverables)
            .SelectMany(deliverable => deliverable.Reviewers, (deliverable, reviewer) => new HeldValue<long?> { TaskId = deliverable.Review.TaskId, Value = reviewer.PersonId })
            .Distinct();

    /// <summary>The tags of each task that the project lists.</summary>
    private IQueryable<HeldValue<long?>> Tags(FilterRun run) =>
        db.TaskTags.Where(tagged => db.ProjectTags.Any(listed => listed.ProjectId == run.ProjectId && listed.TagId == tagged.TagId)).Select(tagged => new HeldValue<long?> { TaskId = tagged.TaskId, Value = tagged.TagId });

    /// <summary>How many of <paramref name="homes" /> have each section: their own and those of the tasks above them, and none only where neither they nor a task above them has one.</summary>
    private IQueryable<HeldCount<long?>> CountSections(IQueryable<TaskHome> homes, FilterRun run)
    {
        IQueryable<TaskHome> holding = db.TaskHomes.Where(home => home.ProjectId == run.ProjectId && home.SectionId != null);
        var inherited = homes.Join(db.TaskAncestors, home => home.TaskId, above => above.TaskId, (home, above) => new { home.TaskId, Own = home.SectionId, above.AncestorId })
            .Join(holding, below => below.AncestorId, home => home.TaskId, (below, home) => new { below.TaskId, below.Own, Above = home.SectionId })
            .Where(below => below.Own != below.Above);
        IQueryable<HeldCount<long?>> added = Counted(inherited.Select(below => new HeldValue<long?> { TaskId = below.TaskId, Value = below.Above }).Distinct());
        IQueryable<HeldCount<long?>> taken = inherited.Where(below => below.Own == null).Select(below => below.TaskId).Distinct()
            .GroupBy(_ => 1).Select(group => new HeldCount<long?> { Value = null, IsAlways = false, Count = -group.Count() });
        return Counted(homes.Select(home => new HeldValue<long?> { TaskId = home.TaskId, Value = home.SectionId })).Concat(added).Concat(taken);
    }

    private IQueryable<HeldValue<long?>> Forms(FilterRun run)
    {
        IQueryable<long> named = db.Forms.Where(run.IsFormNamed()).Select(form => form.Id);
        return db.TaskHomes.Where(home => home.ProjectId == run.ProjectId)
            .Join(db.FilledForms, home => home.TaskId, filled => filled.TaskId, (_, filled) => new HeldValue<long?> { TaskId = filled.TaskId, Value = named.Contains(filled.FormId) ? filled.FormId : UNNAMED })
            .Distinct();
    }
}
