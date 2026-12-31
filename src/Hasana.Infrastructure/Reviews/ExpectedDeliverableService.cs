using Hasana.Application.Extensions;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Teams;
using Hasana.Application.Validation;
using Hasana.Domain.Activity;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Reviews;

internal sealed class ExpectedDeliverableService(
    HasanaDbContext db,
    IWorkChanges changes,
    ITaskAccess tasks,
    IExpectedDeliverables expected,
    IDeliverableKinds kinds,
    ITaskReviewers reviewers,
    IActivityLog activity,
    INoticeProducer notices,
    IChangeActor actor,
    ISharedReads reads) : IExpectedDeliverableService
{
    public Task<ExpectedDeliverableOptions> GetOptionsAsync(long taskId, CancellationToken cancellationToken) => reads.ReadTogetherAsync(async () =>
    {
        TaskItem task = await tasks.RequireReadAsync(taskId, cancellationToken);
        if (await expected.FindBarAsync(task, cancellationToken) is not null)
            return ExpectedDeliverableOptions.NONE;

        IReadOnlyList<DeliverableKind> offered = (await kinds.ReadOfferedAsync(task, cancellationToken)).Offered;
        List<Team> teams = await db.ReadTeamsInUseAsync(cancellationToken);
        return new ExpectedDeliverableOptions(offered.Select(DeliverableKindView.From).ToList(), await ReadApproversAsync(task, cancellationToken), teams.Select(TeamSummary.From).ToList());
    });

    public async Task SaveAsync(ExpectedDeliverableForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await ChangeAsync(form.TaskId, async task =>
        {
            ExpectedDeliverable item = form.Id is { } id
                ? await FindAsync(task.Id, id, cancellationToken) ?? throw new RefusedException(Refusal.UnknownExpectedDeliverable)
                : await AddAsync(task, cancellationToken);
            if (form.Id is not null && form.Before != item.Values)
                throw new RefusedException(Refusal.ExpectedDeliverableChangedMeanwhile);

            Writing writing = new(task, item, form);
            await SetKindAsync(writing, cancellationToken);
            await SetApproverAsync(writing, cancellationToken);
            item.Name = form.Name.Trim();
            item.Note = form.Note.Trim();
            if (form.Id is not null && db.Entry(item).State == EntityState.Unchanged)
                return;

            activity.Record(task, await EntryOfAsync(item, form.Id is null ? ActivityKind.ExpectedDeliverableAdded : ActivityKind.ExpectedDeliverableChanged, cancellationToken));
            await notices.ProduceExpectedChangedAsync(task, cancellationToken);
        }, cancellationToken);
    }

    public Task RemoveAsync(RemoveExpectedDeliverableForm form, CancellationToken cancellationToken) => ChangeAsync(form.TaskId, async task =>
    {
        if (await FindAsync(task.Id, form.Id, cancellationToken) is not { } item)
            return;

        db.ExpectedDeliverables.Remove(item);
        activity.Record(task, await EntryOfAsync(item, ActivityKind.ExpectedDeliverableRemoved, cancellationToken));
        await notices.ProduceExpectedChangedAsync(task, cancellationToken);
    }, cancellationToken);

    /// <summary>Runs <paramref name="decide" /> on the task with <paramref name="taskId" /> when the caller may change its Expected deliverables now.</summary>
    private Task ChangeAsync(long taskId, Func<TaskItem, Task> decide, CancellationToken cancellationToken) => changes.ChangeTaskAsReaderAsync(taskId, async task =>
    {
        if (await expected.FindBarAsync(task, cancellationToken) is { } bar)
            throw new RefusedException(bar);

        await decide(task);
    }, cancellationToken);

    private Task<ExpectedDeliverable?> FindAsync(long taskId, long id, CancellationToken cancellationToken) =>
        db.ExpectedDeliverables.Include(item => item.Kind).SingleOrDefaultAsync(item => item.Id == id && item.TaskId == taskId, cancellationToken);

    private async Task<ExpectedDeliverable> AddAsync(TaskItem task, CancellationToken cancellationToken)
    {
        if (await db.ExpectedDeliverables.CountAsync(item => item.TaskId == task.Id, cancellationToken) >= ExpectedDeliverable.MAX_PER_TASK)
            throw new RefusedException(Refusal.ExpectedDeliverableLimitReached);

        return db.ExpectedDeliverables.Add(new ExpectedDeliverable { TaskId = task.Id }).Entity;
    }

    /// <summary>Gives the item of <paramref name="writing" /> the kind its form asks for, which the task offers unless the item has it already.</summary>
    private async Task SetKindAsync(Writing writing, CancellationToken cancellationToken)
    {
        long? kindId = writing.Form.KindId;
        if (writing.Item.KindId == kindId)
            return;

        if (kindId is { } offeredId)
            await kinds.RequireOfferedAsync(writing.Task, offeredId, cancellationToken);

        writing.Item.KindId = kindId;
    }

    /// <summary>Has the person or team the form of <paramref name="writing" /> names approve its item, whom the caller may name unless the item has them already.</summary>
    private async Task SetApproverAsync(Writing writing, CancellationToken cancellationToken)
    {
        (TaskItem task, ExpectedDeliverable item, ExpectedDeliverableForm form) = writing;
        if (form.Approver == item.NamedApprover)
            return;

        if (form.Approver is { IsTeam: true } team)
            await db.RequireTeamInUseAsync(team.Id, cancellationToken);
        else if (form.Approver is { } person)
            await RequireMayNameAsync(task, person.Id, cancellationToken);

        item.NamedApprover = form.Approver;
    }

    /// <summary>Refuses unless the caller may name the person with <paramref name="personId" /> to approve an Expected deliverable of <paramref name="task" />.</summary>
    private async Task RequireMayNameAsync(TaskItem task, long personId, CancellationToken cancellationToken)
    {
        if (personId == task.AssigneeId)
            throw new RefusedException(Refusal.AssigneeNotApprover);

        await reviewers.RequireAbleAsync(AskedPeople.On(task, [personId]), cancellationToken);
        if ((await ReadApproversAsync(task, cancellationToken)).All(approver => approver.Id != personId))
            throw new RefusedException(Refusal.ReviewReviewerNotAllowed);
    }

    /// <summary>The people the caller may name to approve an Expected deliverable of <paramref name="task" />, themselves among them and its assignee not, by name.</summary>
    private async Task<IReadOnlyList<PersonSummary>> ReadApproversAsync(TaskItem task, CancellationToken cancellationToken)
    {
        long callerId = actor.RequirePersonId();
        HashSet<long> named = (await reviewers.ReadDirectCandidatesAsync(task, callerId, cancellationToken)).Select(person => person.Id).Append(callerId).ToHashSet();
        return (await reviewers.ReadEligibleAsync(task, cancellationToken)).Where(person => named.Contains(person.Id) && person.Id != task.AssigneeId).ToList();
    }

    /// <summary>The entry of <paramref name="kind" /> about <paramref name="item" />.</summary>
    private async Task<ActivityChange> EntryOfAsync(ExpectedDeliverable item, ActivityKind kind, CancellationToken cancellationToken)
    {
        DeliverableKind? expectedKind = item.KindId is { } kindId ? await db.DeliverableKinds.FindAsync([kindId], cancellationToken) : null;
        ExpectedDeliverableName name = ExpectedDeliverableName.Of(item.Name, expectedKind is null ? null : (expectedKind.Name, expectedKind.Carries));
        return new ActivityChange(kind, name.Carries?.ToString(), name.Name);
    }

    /// <summary>What a form writes on an item of a task.</summary>
    private readonly record struct Writing(TaskItem Task, ExpectedDeliverable Item, ExpectedDeliverableForm Form);
}
