using Hasana.Application.Calendar;
using Hasana.Application.SignIn;
using Hasana.Application.TaskTemplates;
using Hasana.Domain.Activity;
using Hasana.Domain.Calendar;
using Hasana.Domain.Comments;
using Hasana.Domain.Search;
using Hasana.Domain.Tasks;
using Hasana.Domain.TaskTemplates;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Tasks;

namespace Hasana.Infrastructure.TaskTemplates;

internal sealed class TemplateTasks(
    IWorkChanges changes,
    INewTasks newTasks,
    ITaskHands hands,
    IActivityLog activity,
    IMarkdownText markdownText,
    IWorkingCalendarService calendars,
    ICurrentSession session,
    TimeProvider clock) : ITemplateTasks
{
    public async Task<IReadOnlyList<long>> MakeAsync(TaskTemplate template, TaskFromTemplateForm form, CancellationToken cancellationToken)
    {
        List<TaskTemplateTask> planned = template.Tasks.OrderBy(task => task.Position).ToList();
        ActivityChange created = new(ActivityKind.Created);
        TaskItem task = await newTasks.AddAsync(new NewTask(template.ProjectId, form.Name.Trim(), created) { SectionId = form.SectionId }, cancellationToken);
        List<TaskItem> made = [task, .. AddSubtasks(task, planned.Skip(1))];
        foreach ((TaskItem added, TaskTemplateTask plan) in made.Zip(planned))
            added.Describe(StoredText.Of(plan.Description, markdownText));

        await changes.SaveSoFarAsync(cancellationToken);
        foreach (TaskItem subtask in made.Skip(1))
            activity.Record(subtask.Parent!, new ActivityChange(ActivityKind.SubtaskAdded, To: subtask.Name, TargetId: subtask.Id));

        await GiveAsync(made.Zip(planned), template.Project.TeamId, cancellationToken);
        return made.Select(added => added.Id).ToList();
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

    /// <summary>Dates each task as its plan says and gives it to the plan's assignee, in a project of the team with <paramref name="teamId" />.</summary>
    private async Task GiveAsync(IEnumerable<(TaskItem Task, TaskTemplateTask Plan)> made, long teamId, CancellationToken cancellationToken)
    {
        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        Dictionary<TemplateAssignee, AssignmentPlacement?> placements = new();
        List<PlacedTask> given = new();
        foreach ((TaskItem task, TaskTemplateTask plan) in made)
        {
            TemplateAssignee assignee = TemplateAssignee.From(plan);
            if (!placements.TryGetValue(assignee, out AssignmentPlacement? placement))
                placements[assignee] = placement = await PlaceAsync(assignee, teamId, cancellationToken);

            SetDates(task, new Handover(placement, placement is { } placed && placed.TeamId != teamId, DayAfter(calendar, plan.StartAfter), DayAfter(calendar, plan.DueAfter)));
            if (placement is { } place)
                given.Add(new PlacedTask(task, place));
        }

        await hands.GiveNewAsync(given, cancellationToken);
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
    ///     Gives <paramref name="task" /> its dates before it is handed over: another team than the project's is only asked for the Due date, and a task that waits in Intake
    ///     gets no Start date.
    /// </summary>
    private static void SetDates(TaskItem task, Handover handover)
    {
        if (handover.IsToAnotherTeam)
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
}
