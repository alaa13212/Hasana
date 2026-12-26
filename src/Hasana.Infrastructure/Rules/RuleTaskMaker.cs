using Hasana.Application.Calendar;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Extensions;
using Hasana.Domain.Activity;
using Hasana.Domain.Calendar;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Projects;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Rules;

internal sealed class RuleTaskMaker(
    HasanaDbContext db,
    IWorkChanges changes,
    IProjectAccess projects,
    INewTasks newTasks,
    ITaskHands hands,
    ITaskFollowing following,
    IRuleDates dates,
    IRelatedTaskLinks related,
    IActivityLog activity,
    IWorkingCalendarService calendars,
    TimeProvider clock) : IRuleTaskMaker
{
    public Task AddSubtasksAsync(RuleDeed deed, CancellationToken cancellationToken) =>
        changes.ChangeTaskUnderParentsAsync(deed.TaskId, async parent =>
        {
            await db.Entry(parent).Collection(task => task.Ancestors).LoadAsync(cancellationToken);
            int position = await db.SectionsOfTask(parent.Id).NextPlaceAsync(null, cancellationToken);
            List<MadeTask> made = deed.Effect.NewTasks!.Tasks.Select((plan, index) => new MadeTask(newTasks.AddSubtask(new NewSubtask(parent, NameOf(plan, parent), position + index)), plan)).ToList();
            await changes.SaveSoFarAsync(cancellationToken);
            foreach (MadeTask subtask in made)
                activity.Record(parent, new ActivityChange(ActivityKind.SubtaskAdded, To: subtask.Task.Name, TargetId: subtask.Task.Id));

            await GiveAsync(made, new Origin(parent, parent.Project.TeamId), cancellationToken);
        }, cancellationToken);

    public Task CreateAsync(RuleDeed deed, CancellationToken cancellationToken) =>
        changes.ChangeTaskAsReaderAsync(deed.TaskId, async source =>
        {
            (RuleEffect effect, RuleNewTask plan) = (deed.Effect, deed.Effect.NewTasks!.Tasks.Single());
            long teamId = (await projects.RequireWorkOnProjectAsync(effect.ProjectId!.Value, cancellationToken)).TeamId;
            NewTask wanted = new(effect.ProjectId.Value, NameOf(plan, source), new ActivityChange(ActivityKind.Created)) { SectionId = effect.SectionId };
            TaskItem task = await newTasks.AddAsync(wanted, cancellationToken);
            await changes.SaveSoFarAsync(cancellationToken);
            if (await related.CheckAsync(source.Id, task.Id, cancellationToken) is { } refusal)
                throw new RefusedException(refusal);

            await related.RelateAsync(source.Id, task.Id, cancellationToken);
            task.RequesterId = await FindRequesterAsync(source, cancellationToken);
            await GiveAsync([new MadeTask(task, plan)], new Origin(source, teamId), cancellationToken);
            if (task.RequesterId is { } requesterId && requesterId != task.AssigneeId)
                await following.AddAsync([task.Id], [requesterId], cancellationToken);
        }, cancellationToken);

    private static string NameOf(RuleNewTask plan, TaskItem source) => plan.NameFor(source.Name).CutTo(TaskItem.MAX_NAME_LENGTH);

    /// <summary>Who asked for <paramref name="source" />, its Requester or else the person who created it; null for neither.</summary>
    private async Task<long?> FindRequesterAsync(TaskItem source, CancellationToken cancellationToken) =>
        source.RequesterId ?? await db.CreatorIdsOf(source.Id).FirstOrDefaultAsync(cancellationToken);

    /// <summary>
    ///     Gives each of <paramref name="made" />, new and saved, to whom its plan names and the date the plan counts from today: a Due date, or a Requested date when another team is
    ///     asked for the task, for which no Rule that led to it starts. One that lands in an Intake without a Requester gets who asked for the task it comes from.
    /// </summary>
    private async Task GiveAsync(IReadOnlyList<MadeTask> made, Origin origin, CancellationToken cancellationToken)
    {
        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        IEnumerable<DatedTask<(long? PersonId, long? TeamId)>> dated = made.Select(item =>
            new DatedTask<(long? PersonId, long? TeamId)>(item.Task, (item.Plan.PersonId, item.Plan.TeamId), null, item.Plan.Due?.From(calendar.Today, calendar)));
        IReadOnlyList<PlacedTask> given = await hands.PlaceDatedAsync(dated, new AssigneePlaces<(long? PersonId, long? TeamId)>(origin.TeamId, assignee => PlaceAsync(assignee, origin.TeamId, cancellationToken)));
        await hands.GiveNewAsync(given, cancellationToken);
        await dates.NoteCausesAsync(made.Select(item => item.Task).ToList(), RuleDateExtensions.OF_TASK, cancellationToken);
        List<TaskItem> waiting = made.Select(item => item.Task).Where(task => task is { IsInIntake: true, RequesterId: null }).ToList();
        if (waiting.Count == 0 || await FindRequesterAsync(origin.Source, cancellationToken) is not { } requesterId)
            return;

        foreach (TaskItem task in waiting)
            task.RequesterId = requesterId;

        await following.AddAsync(waiting.Select(task => task.Id).ToList(), [requesterId], cancellationToken);
    }

    /// <summary>Where a new task of the team with <paramref name="teamId" /> goes that a Rule gives to <paramref name="assignee" />; null for nobody.</summary>
    private async Task<AssignmentPlacement?> PlaceAsync((long? PersonId, long? TeamId) assignee, long teamId, CancellationToken cancellationToken) =>
        assignee is (null, null) ? null : await hands.PlaceNewAsAskedAsync(teamId, new AssignTaskForm { PersonId = assignee.PersonId, TeamId = assignee.TeamId }, cancellationToken);

    /// <summary>A task just made, and what the Rule says of it.</summary>
    private readonly record struct MadeTask(TaskItem Task, RuleNewTask Plan);

    /// <summary>What tasks are made for: the task that started the Rule, and the team of the project they are made in.</summary>
    private readonly record struct Origin(TaskItem Source, long TeamId);
}
