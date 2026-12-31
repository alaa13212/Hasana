using Hasana.Application.Calendar;
using Hasana.Application.SignIn;
using Hasana.Application.TaskTemplates;
using Hasana.Domain.Activity;
using Hasana.Domain.Attachments;
using Hasana.Domain.Calendar;
using Hasana.Domain.Comments;
using Hasana.Domain.Projects;
using Hasana.Domain.Reviews;
using Hasana.Domain.Search;
using Hasana.Domain.Tasks;
using Hasana.Domain.TaskTemplates;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Projects;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.TaskTemplates;

internal sealed class TemplateTasks(
    HasanaDbContext db,
    IWorkChanges changes,
    INewTasks newTasks,
    ITaskHands hands,
    ITemplateOffers offers,
    IProjectReaders readers,
    IActivityLog activity,
    IProjectActivityLog projectActivity,
    IMarkdownText markdownText,
    IWorkingCalendarService calendars,
    ICurrentSession session,
    TimeProvider clock) : ITemplateTasks
{
    public async Task<MadeTasks> MakeAsync(TaskTemplate template, TemplateUse use, CancellationToken cancellationToken)
    {
        Project project = template.Project!;
        List<TaskTemplateTask> planned = template.Tasks.OrderBy(task => task.Position).ToList();
        TemplateOffer offer = await offers.ReadAsync(TemplatePartIds.Of(planned), own: null, cancellationToken);
        LeftOutParts leftOut = new(offer);
        TaskItem task = use.Under is { } under
            ? newTasks.AddSubtask(new NewSubtask(under.Parent, use.Name, under.Position) { SectionId = use.SectionId })
            : await newTasks.AddAsync(new NewTask(template.HomeId, use.Name, new ActivityChange(ActivityKind.Created)) { SectionId = use.SectionId }, cancellationToken);
        List<PlannedTask> made = new List<TaskItem> { task }.Concat(AddSubtasks(task, planned.Skip(1))).Zip(planned, (added, plan) => new PlannedTask(added, plan)).ToList();
        foreach ((TaskItem added, TaskTemplateTask plan) in made)
        {
            added.Describe(StoredText.Of(plan.Description, markdownText, cancellationToken));
            if (plan.IsMilestone)
                added.MarkMilestone();
        }

        Listing listing = new(template.HomeId, offer, leftOut);
        await AddHomesAsync(made, listing, cancellationToken);
        AddFieldsAndTags(made, listing);
        AddDependencies(made);
        FileCopies files = new(leftOut, session.RequirePersonId(), clock.GetUtcNow());
        IReadOnlyDictionary<long, long> countingIds = await db.ReadCountingKindIdsAsync(planned.SelectMany(plan => plan.Expected).Select(expected => expected.KindId), project.TeamId, cancellationToken);
        db.ExpectedDeliverables.AddRange(made.SelectMany(pair => pair.Plan.Expected.OrderBy(expected => expected.Id).Select(expected => new ExpectedDeliverable { Task = pair.Task, Values = expected.Values.Renewed(countingIds) })));
        foreach ((TaskItem added, TaskTemplateTask plan) in made)
        {
            foreach (Attachment file in files.Copy(plan).Concat(files.CopyPictures(template, [plan], cancellationToken)))
            {
                file.Task = added;
                db.Attachments.Add(file);
            }
        }

        await changes.SaveSoFarAsync(cancellationToken);
        foreach ((TaskItem added, TaskTemplateTask plan) in made)
            added.Describe(files.Describe(plan, markdownText, cancellationToken));

        foreach (TaskItem subtask in made.Select(item => item.Task).Where(added => added.Parent is not null))
            activity.Record(subtask.Parent!, new ActivityChange(ActivityKind.SubtaskAdded, To: subtask.Name, TargetId: subtask.Id));

        foreach (TaskItem milestone in made.Select(item => item.Task).Where(added => added.IsMilestone))
            projectActivity.Record(milestone.ProjectId, ProjectActivityChange.OfMilestone(ProjectActivityKind.MilestoneMarked, milestone));

        IReadOnlyDictionary<TaskItem, long> firstFollowers = await GiveAsync(made, new Giving(project.TeamId, use.Days), cancellationToken);
        long[] followerIds = planned.SelectMany(plan => plan.Followers).Select(follower => follower.PersonId).Distinct().ToArray();
        IReadOnlySet<long> readerIds = await readers.AmongAsync(project, followerIds, cancellationToken);
        foreach ((TaskItem added, TaskTemplateTask plan) in made)
        {
            foreach (TemplateTaskFollower gone in plan.Followers.Where(follower => !readerIds.Contains(follower.PersonId)))
                leftOut.Add(gone);

            IEnumerable<long> addedIds = plan.Followers.Select(follower => follower.PersonId).Where(readerIds.Contains);
            db.TaskFollowers.AddRange(addedIds.Where(id => firstFollowers.GetValueOrDefault(added) != id).Select(id => new TaskFollower { TaskId = added.Id, PersonId = id }));
        }

        return new MadeTasks(made.Select(item => item.Task.Id).ToList(), leftOut.ToLeftOut(), await ReadDivertedAsync(made, cancellationToken));
    }

    /// <summary>Those of <paramref name="made" />, given to their assignees, that did not go as planned. Has the changes looked for first, so that the teams it loads are set on the tasks.</summary>
    private async Task<IReadOnlyList<DivertedTask>> ReadDivertedAsync(IReadOnlyList<PlannedTask> made, CancellationToken cancellationToken)
    {
        db.ChangeTracker.DetectChanges();
        long[] teamIds = made.Select(planned => planned.Task.AssigneeTeamId).OfType<long>().Distinct().ToArray();
        await db.Teams.Where(team => teamIds.Contains(team.Id)).LoadAsync(cancellationToken);
        return made.Select(planned => DivertedTask.From(planned.Task, planned.Plan)).OfType<DivertedTask>().ToList();
    }

    /// <summary>Adds the subtasks <paramref name="planned" /> below <paramref name="task" />, each under the last one a step less deep; answers them in the same order.</summary>
    private List<TaskItem> AddSubtasks(TaskItem task, IEnumerable<TaskTemplateTask> planned)
    {
        List<TaskItem> added = new();
        List<TaskItem> path = [task];
        foreach (TaskTemplateTask plan in planned)
        {
            path.RemoveRange(plan.Depth, path.Count - plan.Depth);
            TaskItem parent = path[^1];
            TaskItem subtask = newTasks.AddSubtask(new NewSubtask(parent, plan.Name, added.Count(sibling => sibling.Parent == parent) + 1));
            added.Add(subtask);
            path.Add(subtask);
        }

        return added;
    }

    /// <summary>Lists each task last in no section of the other projects its plan names that the caller may add tasks to, unless a task above it is listed there.</summary>
    private async Task AddHomesAsync(IReadOnlyList<PlannedTask> made, Listing listing, CancellationToken cancellationToken)
    {
        (_, TemplateOffer offer, LeftOutParts leftOut) = listing;
        long[] projectIds = made.SelectMany(planned => planned.Plan.Projects).Select(project => project.ProjectId).Where(offer.CanAddTo).Distinct().ToArray();
        Dictionary<long, int> last = await db.TaskHomes.IgnoreQueryFilters().Where(home => projectIds.Contains(home.ProjectId) && home.SectionId == null)
            .GroupBy(home => home.ProjectId).ToDictionaryAsync(homes => homes.Key, homes => homes.Max(home => home.Position), cancellationToken);
        foreach ((TaskItem task, TaskTemplateTask plan) in made)
        {
            foreach (TemplateTaskProject project in plan.Projects)
            {
                if (!offer.CanAddTo(project.ProjectId))
                {
                    leftOut.Add(project);
                    continue;
                }

                if (project.ProjectId == listing.ProjectId || task.Ancestors.Any(above => above.Ancestor.Homes.Any(home => home.ProjectId == project.ProjectId)))
                    continue;

                int position = last[project.ProjectId] = last.GetValueOrDefault(project.ProjectId) + 1;
                task.Homes.Add(new TaskHome { ProjectId = project.ProjectId, Position = position });
            }
        }
    }

    /// <summary>Gives each task the field values and tags of its plan that one of its projects lists.</summary>
    private void AddFieldsAndTags(IReadOnlyList<PlannedTask> made, Listing listing)
    {
        (long projectId, TemplateOffer offer, LeftOutParts leftOut) = listing;
        IReadOnlySet<long> usable = offer.ReadableProjects.Keys.Where(offer.CanAddTo).ToHashSet();
        IReadOnlyList<TemplateTaskHomes> homes = made.Select(planned => planned.Plan).HomesAlong(projectId, usable);
        foreach (((TaskItem task, TaskTemplateTask plan), (IReadOnlySet<long> projectIds, IReadOnlySet<long> skippedIds)) in made.Zip(homes))
        {
            foreach (TemplateTaskField value in plan.Fields)
            {
                if (!offer.IsFieldListed(value.CustomFieldId, projectIds))
                {
                    leftOut.Add(value, skippedIds);
                    continue;
                }

                TaskFieldValue given = TaskFieldValue.From(value.CustomFieldId, value);
                given.Task = task;
                db.TaskFieldValues.Add(given);
            }

            foreach (TemplateTaskTag tag in plan.Tags)
            {
                if (offer.IsTagListed(tag.TagId, projectIds))
                    db.TaskTags.Add(new TaskTag { Task = task, TagId = tag.TagId });
                else
                    leftOut.Add(tag, skippedIds);
            }
        }
    }

    private void AddDependencies(IReadOnlyList<PlannedTask> made)
    {
        Dictionary<long, TaskItem> byPlanId = made.ToDictionary(planned => planned.Plan.Id, planned => planned.Task);
        foreach ((TaskItem task, TaskTemplateTask plan) in made)
            db.Dependencies.AddRange(plan.BlockedBy.Select(link => new Dependency { BlockingTask = byPlanId[link.BlockingTaskId], BlockedTask = task, Type = link.Type }));
    }

    /// <summary>
    ///     Dates each task and gives it to the plan's assignee, as <paramref name="giving" /> says; answers who follows each given one from then on.
    /// </summary>
    private async Task<IReadOnlyDictionary<TaskItem, long>> GiveAsync(IReadOnlyList<PlannedTask> made, Giving giving, CancellationToken cancellationToken)
    {
        long teamId = giving.TeamId;
        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        IEnumerable<DatedTask<TemplateAssignee>> dated = made.Select(planned =>
        {
            TaskDays days = giving.Days?[planned.Plan.Id] ?? new TaskDays(DayAfter(calendar, planned.Plan.StartAfter), DayAfter(calendar, planned.Plan.DueAfter));
            return new DatedTask<TemplateAssignee>(planned.Task, TemplateAssignee.From(planned.Plan), days.Start, days.Due);
        });
        IReadOnlyList<PlacedTask> given = await hands.PlaceDatedAsync(dated, new AssigneePlaces<TemplateAssignee>(teamId, assignee => PlaceAsync(assignee, teamId, cancellationToken)));
        HashSet<TaskItem> askedOfOthers = given.Where(placed => placed.Placement.TeamId != teamId).Select(placed => placed.Task).ToHashSet();
        foreach ((TaskItem task, TaskTemplateTask plan) in made)
        {
            if (!askedOfOthers.Contains(task) && plan.Repeat is { } repeat && task.DueDate is { } due)
                task.Repeat = Repeat.Start(repeat.Pattern, due).FirstSetBy(session.RequirePersonId());
        }

        await hands.GiveNewAsync(given, cancellationToken);
        return given.ToDictionary(placed => placed.Task, placed => placed.Placement.AssigneeId ?? session.RequirePersonId());
    }

    /// <summary>Where a task of the team with <paramref name="teamId" /> goes that is given to <paramref name="assignee" />; null for nobody, and for a retired team or a person of one.</summary>
    private async Task<AssignmentPlacement?> PlaceAsync(TemplateAssignee assignee, long teamId, CancellationToken cancellationToken) => assignee.Kind switch
    {
        TemplateAssigneeKind.Nobody => null,
        TemplateAssigneeKind.Team or TemplateAssigneeKind.Person when await db.IsTeamRetiredAsync(assignee.TeamId, cancellationToken) => null,
        TemplateAssigneeKind.Team => new AssignmentPlacement(assignee.TeamId!.Value),
        TemplateAssigneeKind.Person => await hands.PlaceNewAsync(new AssigneeWish(teamId, assignee.PersonId!.Value, assignee.TeamId), cancellationToken),
        TemplateAssigneeKind.User => await hands.PlaceNewAsync(new AssigneeWish(teamId, session.RequirePersonId()), cancellationToken),
        _ => throw new ArgumentOutOfRangeException(nameof(assignee)),
    };

    private static DateOnly? DayAfter(WorkingCalendar calendar, int? workingDays) =>
        workingDays is { } count ? calendar.AddWorkingDays(calendar.Today, count) : null;

    /// <summary>The team whose project the tasks are in, and the days of each by its id in the template; null for those its plan counts from today.</summary>
    private readonly record struct Giving(long TeamId, IReadOnlyDictionary<long, TaskDays>? Days);

    /// <summary>The template's project, what the caller may use, and what is left out so far.</summary>
    private readonly record struct Listing(long ProjectId, TemplateOffer Offer, LeftOutParts LeftOut);

    /// <summary>A task being made, and the task of the template it is made from.</summary>
    private readonly record struct PlannedTask(TaskItem Task, TaskTemplateTask Plan);
}
