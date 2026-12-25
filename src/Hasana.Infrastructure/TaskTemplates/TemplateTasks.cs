using Hasana.Application.Calendar;
using Hasana.Application.SignIn;
using Hasana.Application.TaskTemplates;
using Hasana.Domain.Activity;
using Hasana.Domain.Attachments;
using Hasana.Domain.Calendar;
using Hasana.Domain.Comments;
using Hasana.Domain.Projects;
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
    public async Task<MadeTasks> MakeAsync(TaskTemplate template, TaskFromTemplateForm form, CancellationToken cancellationToken)
    {
        List<TaskTemplateTask> planned = template.Tasks.OrderBy(task => task.Position).ToList();
        TemplateOffer offer = await offers.ReadAsync(TemplatePartIds.Of(planned), cancellationToken);
        LeftOutParts leftOut = new(offer);
        ActivityChange created = new(ActivityKind.Created);
        TaskItem task = await newTasks.AddAsync(new NewTask(template.ProjectId, form.Name.Trim(), created) { SectionId = form.SectionId }, cancellationToken);
        List<PlannedTask> made = new List<TaskItem> { task }.Concat(AddSubtasks(task, planned.Skip(1))).Zip(planned, (added, plan) => new PlannedTask(added, plan)).ToList();
        foreach ((TaskItem added, TaskTemplateTask plan) in made)
        {
            added.Describe(StoredText.Of(plan.Description, markdownText, cancellationToken));
            if (plan.IsMilestone)
                added.MarkMilestone();
        }

        Listing listing = new(template.ProjectId, offer, leftOut);
        await AddHomesAsync(made, listing, cancellationToken);
        AddFieldsAndTags(made, listing);
        AddDependencies(made);
        FileCopies files = new(leftOut, session.RequirePersonId(), clock.GetUtcNow());
        foreach ((TaskItem added, TaskTemplateTask plan) in made)
        {
            foreach (Attachment file in files.Copy(plan))
            {
                file.Task = added;
                db.Attachments.Add(file);
            }
        }

        await changes.SaveSoFarAsync(cancellationToken);
        foreach ((TaskItem added, TaskTemplateTask plan) in made)
            added.Describe(files.Describe(plan, markdownText, cancellationToken));

        foreach (TaskItem subtask in made.Skip(1).Select(item => item.Task))
            activity.Record(subtask.Parent!, new ActivityChange(ActivityKind.SubtaskAdded, To: subtask.Name, TargetId: subtask.Id));

        foreach (TaskItem milestone in made.Select(item => item.Task).Where(added => added.IsMilestone))
            projectActivity.Record(milestone.ProjectId, ProjectActivityChange.OfMilestone(ProjectActivityKind.MilestoneMarked, milestone));

        IReadOnlyDictionary<TaskItem, long> firstFollowers = await GiveAsync(made, template.Project.TeamId, cancellationToken);
        long[] followerIds = planned.SelectMany(plan => plan.Followers).Select(follower => follower.PersonId).Distinct().ToArray();
        IReadOnlySet<long> readerIds = await readers.AmongAsync(template.Project, followerIds, cancellationToken);
        foreach ((TaskItem added, TaskTemplateTask plan) in made)
        {
            foreach (TemplateTaskFollower gone in plan.Followers.Where(follower => !readerIds.Contains(follower.PersonId)))
                leftOut.Add(gone);

            IEnumerable<long> addedIds = plan.Followers.Select(follower => follower.PersonId).Where(readerIds.Contains);
            db.TaskFollowers.AddRange(addedIds.Where(id => firstFollowers.GetValueOrDefault(added) != id).Select(id => new TaskFollower { TaskId = added.Id, PersonId = id }));
        }

        return new MadeTasks(made.Select(item => item.Task.Id).ToList(), leftOut.ToLeftOut());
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
                if (offer.IsFieldListed(value.CustomFieldId, projectIds))
                    db.TaskFieldValues.Add(new TaskFieldValue { Task = task, CustomFieldId = value.CustomFieldId, Text = value.Text, Number = value.Number, OptionId = value.OptionId });
                else
                    leftOut.Add(value, skippedIds);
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
    ///     Dates each task as its plan says and gives it to the plan's assignee, in a project of the team with <paramref name="teamId" />; answers who follows each given one
    ///     from then on.
    /// </summary>
    private async Task<IReadOnlyDictionary<TaskItem, long>> GiveAsync(IReadOnlyList<PlannedTask> made, long teamId, CancellationToken cancellationToken)
    {
        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        Dictionary<TemplateAssignee, AssignmentPlacement?> placements = new();
        List<PlacedTask> given = new();
        foreach ((TaskItem task, TaskTemplateTask plan) in made)
        {
            TemplateAssignee assignee = TemplateAssignee.From(plan);
            if (!placements.TryGetValue(assignee, out AssignmentPlacement? placement))
                placements[assignee] = placement = await PlaceAsync(assignee, teamId, cancellationToken);

            Handover handover = new(placement, placement is { } placed && placed.TeamId != teamId, DayAfter(calendar, plan.StartAfter), DayAfter(calendar, plan.DueAfter));
            SetDates(task, handover);
            if (!handover.IsToAnotherTeam && plan.Repeat is { } repeat && task.DueDate is { } due)
                task.Repeat = Repeat.Start(repeat.Pattern, due).FirstSetBy(session.RequirePersonId());

            if (placement is { } place)
                given.Add(new PlacedTask(task, place));
        }

        await hands.GiveNewAsync(given, cancellationToken);
        return given.ToDictionary(placed => placed.Task, placed => placed.Placement.AssigneeId ?? session.RequirePersonId());
    }

    /// <summary>Where a task of the team with <paramref name="teamId" /> goes that is given to <paramref name="assignee" />; null for nobody.</summary>
    private async Task<AssignmentPlacement?> PlaceAsync(TemplateAssignee assignee, long teamId, CancellationToken cancellationToken) => assignee.Kind switch
    {
        TemplateAssigneeKind.Nobody => null,
        TemplateAssigneeKind.Team => new AssignmentPlacement(assignee.TeamId!.Value),
        TemplateAssigneeKind.Person => await hands.PlaceNewAsync(new AssigneeWish(teamId, assignee.PersonId!.Value, assignee.TeamId), cancellationToken),
        TemplateAssigneeKind.User => await hands.PlaceNewAsync(new AssigneeWish(teamId, session.RequirePersonId()), cancellationToken),
        _ => throw new ArgumentOutOfRangeException(nameof(assignee)),
    };

    /// <summary>
    ///     Gives <paramref name="task" /> its dates before it is handed over: another team than the project's is only asked for the Due date, unless the task is a Milestone,
    ///     and a task that waits in Intake gets no Start date.
    /// </summary>
    private static void SetDates(TaskItem task, Handover handover)
    {
        if (handover.IsToAnotherTeam && !task.IsMilestone)
        {
            task.RequestedDate = handover.Due;
            return;
        }

        task.AcceptDueDate(handover.Due);
        if (handover.Placement is not { AssigneeId: null })
            task.SetStartDate(handover.Start);
    }

    private static DateOnly? DayAfter(WorkingCalendar calendar, int? workingDays) =>
        workingDays is { } count ? calendar.AddWorkingDays(calendar.Today, count) : null;

    /// <summary>Where a new task goes, null for nobody, whether that is another team than its project's, and the dates counted for it.</summary>
    private readonly record struct Handover(AssignmentPlacement? Placement, bool IsToAnotherTeam, DateOnly? Start, DateOnly? Due);

    /// <summary>The template's project, what the caller may use, and what is left out so far.</summary>
    private readonly record struct Listing(long ProjectId, TemplateOffer Offer, LeftOutParts LeftOut);

    /// <summary>A task being made, and the task of the template it is made from.</summary>
    private readonly record struct PlannedTask(TaskItem Task, TaskTemplateTask Plan);
}
