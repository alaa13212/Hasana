using Hasana.Application.Extensions;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Validation;
using Hasana.Domain.Attachments;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Reviews;

internal sealed class ExpectedDeliverableService(
    HasanaDbContext db,
    IWorkChanges changes,
    ITaskAccess tasks,
    IExpectedDeliverables expected,
    IExpectedMoves moves,
    IDeliverableKinds kinds,
    ITaskReviewers reviewers,
    ITaskReviews reviews,
    IChangeActor actor,
    ISharedReads reads) : IExpectedDeliverableService, IExpectedListEdits
{
    public Task<ExpectedDeliverableOptions> GetOptionsAsync(long taskId, CancellationToken cancellationToken) => reads.ReadTogetherAsync(async () =>
    {
        TaskItem task = await tasks.RequireReadAsync(taskId, cancellationToken);
        if ((await ReadViewerAsync(task, cancellationToken)).CheckAdd() is not null)
            return ExpectedDeliverableOptions.NONE;

        IReadOnlyList<DeliverableKind> offered = (await kinds.ReadOfferedAsync(task, cancellationToken)).Offered;
        List<Team> teams = await db.ReadTeamsInUseAsync(cancellationToken);
        return ExpectedDeliverableOptions.OnTask(new ExpectedOfferReadout(offered, await ReadApproversAsync(task, cancellationToken), teams));
    });

    public Task<IReadOnlyList<ExpectedDeliverableName>> GetMissingAsync(long taskId, CancellationToken cancellationToken) => reads.ReadTogetherAsync<IReadOnlyList<ExpectedDeliverableName>>(async () =>
    {
        TaskItem task = await tasks.RequireReadAsync(taskId, cancellationToken);
        return (await expected.ReadMissingAsync([task.Id], cancellationToken))[task.Id].ToList();
    });

    public Task SaveAsync(ExpectedDeliverableForm form, CancellationToken cancellationToken) => EditAsync(new AskedListEdit(form.TaskId, [form], []), cancellationToken);

    public Task RemoveAsync(ExpectedDeliverableKey key, CancellationToken cancellationToken) => EditAsync(new AskedListEdit(key.TaskId, [], [key.Id]), cancellationToken);

    public async Task<IReadOnlyList<long>> EditAsync(AskedListEdit asked, CancellationToken cancellationToken)
    {
        foreach (ExpectedDeliverableForm form in asked.Forms)
            RefusalRules.Enforce(form);

        List<ExpectedDeliverable> added = [];
        await ChangeAsync(asked.TaskId, async (task, viewer) =>
        {
            viewer.CheckAdd()?.ToRefusal().Throw();
            List<ExpectedDeliverable> removed = await FindRemovedAsync(asked, viewer, cancellationToken);
            await RequireRoomAsync(asked, removed.Count, cancellationToken);
            added = [];
            HashSet<ExpectedDeliverable> changed = [];
            foreach (ExpectedDeliverableForm form in asked.Forms)
            {
                ExpectedDeliverable item = form.Id is { } id ? await RequireAsync(task.Id, id, cancellationToken) : db.ExpectedDeliverables.Add(new ExpectedDeliverable { TaskId = task.Id }).Entity;
                await WriteAsync(new Writing(task, item, form), viewer, cancellationToken);
                if (form.Id is null)
                    added.Add(item);
                else if (db.Entry(item).State != EntityState.Unchanged)
                    changed.Add(item);
            }

            await moves.EditAsync(new ExpectedListEdit(added, changed.Except(removed).ToList(), removed), cancellationToken);
        }, cancellationToken);
        return added.Select(item => item.Id).ToList();
    }

    public Task HandOverAsync(HandOverForm form, CancellationToken cancellationToken) => ChangeAsync(form.Expected, async (item, viewer) =>
    {
        (form.DeliverableId is null ? item.CheckHandOver(viewer) : item.CheckFill(viewer))?.ToRefusal().Throw();
        HandedWork work = form.DeliverableId is { } deliverableId ? new HandedWork(Deliverable: await RequireDeliverableAsync(item.Task, deliverableId, cancellationToken))
            : form.AttachmentId is { } attachmentId ? new HandedWork(Attachment: await RequireAttachmentAsync(item.TaskId, attachmentId, cancellationToken))
            : default;
        await moves.HandOverAsync(item, work, cancellationToken);
    }, cancellationToken);

    public Task TakeBackAsync(ExpectedDeliverableKey key, CancellationToken cancellationToken) => ChangeAsync(key, (item, viewer) =>
    {
        item.CheckTakeBack(viewer)?.ToRefusal().Throw();
        return item.State == ExpectedState.Delivered ? moves.TakeBackAsync(item, cancellationToken) : Task.CompletedTask;
    }, cancellationToken);

    public async Task MarkNotNeededAsync(NotNeededForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await ChangeAsync(form.Expected, (item, viewer) =>
        {
            item.CheckMarkNotNeeded(viewer)?.ToRefusal().Throw();
            return moves.MarkNotNeededAsync(item, form.Reason.Trim(), cancellationToken);
        }, cancellationToken);
    }

    public Task PutBackAsync(ExpectedDeliverableKey key, CancellationToken cancellationToken) => ChangeAsync(key, async (item, viewer) =>
    {
        if (item.State != ExpectedState.NotNeeded)
            return;

        item.CheckPutBack(viewer)?.ToRefusal().Throw();
        await moves.PutBackAsync(item, cancellationToken);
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
    private async Task<Attachment> RequireAttachmentAsync(long taskId, long attachmentId, CancellationToken cancellationToken) =>
        await db.Attachments.OnTasksThemselves()
            .SingleOrDefaultAsync(attachment => attachment.Id == attachmentId && attachment.TaskId == taskId && ExpectedDeliverable.TAKEN_SCANS.Contains(attachment.Scan), cancellationToken)
        ?? throw new RefusedException(Refusal.UnknownAttachment);

    /// <summary>The Deliverable of <paramref name="task" /> with <paramref name="deliverableId" />, unless another Expected deliverable stands as it.</summary>
    private async Task<Deliverable> RequireDeliverableAsync(TaskItem task, long deliverableId, CancellationToken cancellationToken) =>
        await db.ExpectedDeliverables.AnyAsync(item => item.DeliverableId == deliverableId, cancellationToken) ? throw new RefusedException(Refusal.UnknownDeliverable) : (await reviews.FindStateAsync(task, cancellationToken)).Work?.Deliverables.SingleOrDefault(deliverable => deliverable.Id == deliverableId)
        ?? throw new RefusedException(Refusal.UnknownDeliverable);

    /// <summary>The items <paramref name="asked" /> takes off that are there still, refused unless <paramref name="viewer" /> may remove each.</summary>
    private async Task<List<ExpectedDeliverable>> FindRemovedAsync(AskedListEdit asked, ExpectedViewer viewer, CancellationToken cancellationToken)
    {
        List<ExpectedDeliverable> removed = asked.RemovedIds.Count == 0
            ? []
            : await db.ExpectedDeliverables.Include(item => item.Kind).Where(item => item.TaskId == asked.TaskId && asked.RemovedIds.Contains(item.Id)).OrderBy(item => item.Id).ToListAsync(cancellationToken);
        foreach (ExpectedDeliverable item in removed)
            item.CheckChange(viewer)?.ToRefusal().Throw();

        return removed;
    }

    /// <summary>Refuses unless the list has room for what <paramref name="asked" /> adds once <paramref name="removedCount" /> items are off it.</summary>
    private async Task RequireRoomAsync(AskedListEdit asked, int removedCount, CancellationToken cancellationToken)
    {
        int addedCount = asked.Forms.Count(form => form.Id is null);
        if (addedCount > 0 && await db.ExpectedDeliverables.CountAsync(item => item.TaskId == asked.TaskId, cancellationToken) - removedCount + addedCount > ExpectedDeliverable.MAX_PER_TASK)
            throw new RefusedException(Refusal.ExpectedDeliverableLimitReached);
    }

    /// <summary>Sets on the item of <paramref name="writing" /> what its form says, refused unless <paramref name="viewer" /> may and nobody changed it since they read it.</summary>
    private async Task WriteAsync(Writing writing, ExpectedViewer viewer, CancellationToken cancellationToken)
    {
        (_, ExpectedDeliverable item, ExpectedDeliverableForm form) = writing;
        item.CheckChange(viewer)?.ToRefusal().Throw();
        if (form.Id is not null && form.Before != item.Values)
            throw new RefusedException(Refusal.ExpectedDeliverableChangedMeanwhile);

        await SetKindAsync(writing, cancellationToken);
        await SetApproverAsync(writing, cancellationToken);
        item.Name = form.Name.Trim();
        item.Note = form.Note.Trim();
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
        writing.Item.Kind = kindId is null ? null : await db.DeliverableKinds.FindAsync([kindId], cancellationToken);
    }

    /// <summary>Has the person or team the form of <paramref name="writing" /> names approve its item, whom the caller may name unless the item has them already.</summary>
    private async Task SetApproverAsync(Writing writing, CancellationToken cancellationToken)
    {
        (TaskItem task, ExpectedDeliverable item, ExpectedDeliverableForm form) = writing;
        if (form.Approver == item.NamedApprover)
            return;

        if (form.Approver?.TeamId is { } teamId)
            await db.RequireTeamInUseAsync(teamId, cancellationToken);
        else if (form.Approver?.PersonId is { } personId)
            await RequireMayNameAsync(task, personId, cancellationToken);
        else if (form.Approver is not null)
            throw new RefusedException(Refusal.ReviewReviewerNotAllowed);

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

    /// <summary>What a form writes on an item of a task.</summary>
    private readonly record struct Writing(TaskItem Task, ExpectedDeliverable Item, ExpectedDeliverableForm Form);
}
