using Hasana.Application.Extensions;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Teams;
using Hasana.Application.Validation;
using Hasana.Domain.Activity;
using Hasana.Domain.Attachments;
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
    IExpectedHandOver handOver,
    IDeliverableKinds kinds,
    ITaskReviewers reviewers,
    ITaskReviews reviews,
    IActivityLog activity,
    INoticeProducer notices,
    IChangeActor actor,
    ISharedReads reads) : IExpectedDeliverableService
{
    public Task<ExpectedDeliverableOptions> GetOptionsAsync(long taskId, CancellationToken cancellationToken) => reads.ReadTogetherAsync(async () =>
    {
        TaskItem task = await tasks.RequireReadAsync(taskId, cancellationToken);
        if ((await ReadViewerAsync(task, cancellationToken)).CheckAdd() is not null)
            return ExpectedDeliverableOptions.NONE;

        IReadOnlyList<DeliverableKind> offered = (await kinds.ReadOfferedAsync(task, cancellationToken)).Offered;
        List<Team> teams = await db.ReadTeamsInUseAsync(cancellationToken);
        return new ExpectedDeliverableOptions(offered.Select(DeliverableKindView.From).ToList(), await ReadApproversAsync(task, cancellationToken), teams.Select(TeamSummary.From).ToList());
    });

    public async Task SaveAsync(ExpectedDeliverableForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await ChangeAsync(form.TaskId, async (task, viewer) =>
        {
            viewer.CheckAdd().ThrowIfDenied();
            ExpectedDeliverable item = form.Id is { } id ? await RequireAsync(task.Id, id, cancellationToken) : await AddAsync(task, cancellationToken);
            item.CheckChange(viewer).ThrowIfDenied();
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

    public Task RemoveAsync(ExpectedDeliverableKey key, CancellationToken cancellationToken) => ChangeAsync(key.TaskId, async (task, viewer) =>
    {
        viewer.CheckAdd().ThrowIfDenied();
        if (await expected.FindAsync(task.Id, key.Id, cancellationToken) is not { } item)
            return;

        item.CheckChange(viewer).ThrowIfDenied();
        db.ExpectedDeliverables.Remove(item);
        activity.Record(task, ActivityChange.OfExpected(ActivityKind.ExpectedDeliverableRemoved, item.GoesBy));
        await notices.ProduceExpectedChangedAsync(task, cancellationToken);
    }, cancellationToken);

    public Task HandOverAsync(HandOverForm form, CancellationToken cancellationToken) => ChangeAsync(form.Expected, async (item, viewer) =>
    {
        item.CheckHandOver(viewer).ThrowIfDenied();
        if (form.DeliverableId is { } deliverableId)
            item.HandOver(await RequireFinishedAsync(item, deliverableId, cancellationToken));
        else if (form.AttachmentId is not null || item.Kind is not null)
        {
            await handOver.HandOverAsync(item, await RequireAttachmentAsync(item.TaskId, form.AttachmentId, cancellationToken), cancellationToken);
            return;
        }
        else
            item.HandOver();

        await handOver.FollowUpAsync(item, cancellationToken);
    }, cancellationToken);

    public Task TakeBackAsync(ExpectedDeliverableKey key, CancellationToken cancellationToken) => ChangeAsync(key, (item, viewer) =>
    {
        item.CheckTakeBack(viewer).ThrowIfDenied();
        if (item.State != ExpectedState.Delivered)
            return Task.CompletedTask;

        item.Miss();
        activity.Record(item.Task, ActivityChange.OfExpected(ActivityKind.ExpectedDeliverableTakenBack, item.GoesBy));
        return Task.CompletedTask;
    }, cancellationToken);

    public async Task MarkNotNeededAsync(NotNeededForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await ChangeAsync(new ExpectedDeliverableKey(form.TaskId, form.Id), async (item, viewer) =>
        {
            item.CheckMarkNotNeeded(viewer).ThrowIfDenied();
            string reason = form.Reason.Trim();
            item.MarkNotNeeded(reason, actor.RequirePersonId());
            activity.Record(item.Task, ActivityChange.OfExpected(ActivityKind.ExpectedDeliverableNotNeeded, item.GoesBy) with { Reason = reason });
            await notices.ProduceExpectedNotNeededAsync(item.Task, await expected.ReadAskingPersonIdsAsync(item.Task, cancellationToken), cancellationToken);
        }, cancellationToken);
    }

    public Task PutBackAsync(ExpectedDeliverableKey key, CancellationToken cancellationToken) => ChangeAsync(key, async (item, viewer) =>
    {
        if (item.State != ExpectedState.NotNeeded)
            return;

        item.CheckPutBack(viewer).ThrowIfDenied();
        item.Miss();
        activity.Record(item.Task, ActivityChange.OfExpected(ActivityKind.ExpectedDeliverablePutBack, item.GoesBy));
        await notices.ProduceExpectedChangedAsync(item.Task, cancellationToken);
    }, cancellationToken);

    /// <summary>Runs <paramref name="decide" /> on the task with <paramref name="taskId" /> the caller may read, and on what they may do with its Expected deliverables.</summary>
    private Task ChangeAsync(long taskId, Func<TaskItem, ExpectedViewer, Task> decide, CancellationToken cancellationToken) =>
        changes.ChangeTaskAsReaderAsync(taskId, async task => await decide(task, await ReadViewerAsync(task, cancellationToken)), cancellationToken);

    /// <summary>Runs <paramref name="decide" /> on the Expected deliverable <paramref name="key" /> names, with its task and kind loaded, and on what the caller may do.</summary>
    private Task ChangeAsync(ExpectedDeliverableKey key, Func<ExpectedDeliverable, ExpectedViewer, Task> decide, CancellationToken cancellationToken) =>
        ChangeAsync(key.TaskId, async (task, viewer) => await decide(await RequireAsync(task.Id, key.Id, cancellationToken), viewer), cancellationToken);

    private async Task<ExpectedViewer> ReadViewerAsync(TaskItem task, CancellationToken cancellationToken) =>
        await expected.ReadViewerAsync(task, await tasks.CanChangeAsync(task, cancellationToken), cancellationToken);

    private async Task<ExpectedDeliverable> RequireAsync(long taskId, long id, CancellationToken cancellationToken) =>
        await expected.FindAsync(taskId, id, cancellationToken) ?? throw new RefusedException(Refusal.UnknownExpectedDeliverable);

    /// <summary>The attachment with <paramref name="attachmentId" /> on the task itself, unless the malware scanner holds it back.</summary>
    private async Task<Attachment> RequireAttachmentAsync(long taskId, long? attachmentId, CancellationToken cancellationToken) =>
        await db.Attachments.SingleOrDefaultAsync(attachment => attachment.Id == attachmentId && attachment.TaskId == taskId && !attachment.IsDraft && attachment.CommentId == null && attachment.ReviewRoundId == null && attachment.DecisionRoundId == null
                                                                && (attachment.Scan == ScanState.Ready || attachment.Scan == ScanState.Scanning), cancellationToken)
        ?? throw new RefusedException(Refusal.UnknownAttachment);

    /// <summary>The Deliverable with <paramref name="deliverableId" /> of the task of <paramref name="item" />, which is approved and holds what its kind carries.</summary>
    private async Task<Deliverable> RequireFinishedAsync(ExpectedDeliverable item, long deliverableId, CancellationToken cancellationToken)
    {
        WorkReview? review = (await reviews.FindStateAsync(item.Task, cancellationToken)).Work;
        return review?.Deliverables.SingleOrDefault(deliverable => deliverable.Id == deliverableId && item.Kind is { } kind && kind.Carried.Takes(FinishedWork.Of(deliverable)))
               ?? throw new RefusedException(Refusal.UnknownDeliverable);
    }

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
        return ActivityChange.OfExpected(kind, name);
    }

    /// <summary>What a form writes on an item of a task.</summary>
    private readonly record struct Writing(TaskItem Task, ExpectedDeliverable Item, ExpectedDeliverableForm Form);
}
