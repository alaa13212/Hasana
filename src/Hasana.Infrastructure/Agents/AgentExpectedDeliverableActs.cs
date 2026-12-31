using Hasana.Application.Agents;
using Hasana.Application.Attachments;
using Hasana.Application.Extensions;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Attachments;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.Reviews;

namespace Hasana.Infrastructure.Agents;

internal sealed class AgentExpectedDeliverableActs(ITaskService tasks, IExpectedDeliverableService expected, IExpectedDeliverables list, IReviewService reviews, IAgentAttachments attachments, IWorkChanges changes, IChangeActor actor) : IAgentExpectedDeliverables
{
    public async Task<AgentExpectedOptions> GetOptionsAsync(long taskId, CancellationToken cancellationToken) =>
        AgentExpectedOptions.From(await expected.GetOptionsAsync(taskId, cancellationToken), await reviews.GetRequestOptionsAsync(taskId, cancellationToken));

    public async Task<IReadOnlyList<long>> ChangeAsync(AgentExpectedChange change, CancellationToken cancellationToken)
    {
        AgentList.RequireWithinLimits(
            new AgentList(nameof(change.Items), change.Items?.Count) { Max = ExpectedDeliverable.MAX_PER_TASK },
            new AgentList(nameof(change.RemoveIds), change.RemoveIds?.Count) { Max = ExpectedDeliverable.MAX_PER_TASK });
        IReadOnlyList<long> added = [];
        await changes.ChangeTaskAsReaderAsync(change.TaskId, async task =>
        {
            IReadOnlyList<ExpectedDeliverableView> before = await ReadItemsAsync(task, cancellationToken);
            foreach (AgentExpectedEdit edit in change.Items ?? [])
            {
                ExpectedDeliverableForm form = edit.Id is { } id ? ExpectedDeliverableForm.From(Require(before, id), task.Id) : new ExpectedDeliverableForm { TaskId = task.Id };
                edit.Fill(form);
                await expected.SaveAsync(form, cancellationToken);
            }

            await changes.SaveSoFarAsync(cancellationToken);
            added = (await ReadItemsAsync(task, cancellationToken)).Select(item => item.Id).Except(before.Select(item => item.Id)).ToList();
            foreach (long id in change.RemoveIds ?? [])
                await expected.RemoveAsync(new ExpectedDeliverableKey(task.Id, id), cancellationToken);
        }, cancellationToken);
        return added;
    }

    public async Task HandOverAsync(AgentHandOver work, CancellationToken cancellationToken)
    {
        if (work.IsUnclear)
            throw new RefusedException(Refusal.AgentHandOverUnclear);

        if (work.Link is null && work.File is null)
        {
            await expected.HandOverAsync(new HandOverForm(new ExpectedDeliverableKey(work.TaskId, work.ExpectedId), work.AttachmentId, work.DeliverableId), cancellationToken);
            return;
        }

        AttachmentPlace place = new() { TaskId = work.TaskId, ExpectedDeliverableId = work.ExpectedId };
        IReadOnlyList<AgentLink> links = work.Link is { } link ? [link] : [];
        IReadOnlyList<FileIntake> files = await attachments.DecodeAsync(work.File is { } file ? [file] : [], cancellationToken);
        await attachments.RequireAsync(place, links, cancellationToken);
        await attachments.ChangeWithFilesAsync(files, async stored =>
        {
            await attachments.LinkAsync(place, links, cancellationToken);
            await attachments.AttachAsync(place, stored, cancellationToken);
        }, cancellationToken);
    }

    public Task TakeBackAsync(ExpectedDeliverableKey key, CancellationToken cancellationToken) => changes.ChangeTaskAsReaderAsync(key.TaskId, async task =>
    {
        if (Require(await ReadItemsAsync(task, cancellationToken), key.Id).State == ExpectedState.InReview)
            throw new RefusedException(Refusal.ExpectedDeliverableInReview);

        await expected.TakeBackAsync(key, cancellationToken);
    }, cancellationToken);

    public async Task RequestApprovalAsync(AgentApprovalRequest request, CancellationToken cancellationToken)
    {
        AgentList.RequireWithinLimits(
            [new AgentList(nameof(request.Items), request.Items.Count) { Max = ExpectedDeliverable.MAX_PER_TASK }, .. request.Items.Select(item => new AgentList(nameof(item.Files), item.Files?.Count))]);
        AttachmentPlace unsent = new() { TaskId = request.TaskId, IsForReviewRequest = true };
        await attachments.RequireAsync(unsent, [], cancellationToken);
        TaskDetail task = await tasks.GetTaskAsync(request.TaskId, cancellationToken);
        List<Part> parts = request.Items.Select(asked => new Part(asked, Require(task.Expected.Items, asked.ExpectedId))).ToList();
        RequireApprovers(parts);
        IReadOnlyList<FileIntake> files = await attachments.DecodeAsync(parts.SelectMany(part => part.Files).ToList(), cancellationToken);
        if (files.Count == 0 && parts.TrueForAll(part => !part.IsAskedAgain))
        {
            await AskAsync([]);
            return;
        }

        await attachments.ChangeWithFilesAsync(files, AskAsync, cancellationToken);
        return;

        async Task AskAsync(IReadOnlyList<StoredFile> stored)
        {
            Queue<StoredFile> left = new(stored);
            List<DeliverableForm> forms = new();
            List<(Part Part, IReadOnlyList<StoredFile> Files)> again = new();
            foreach (Part part in parts)
            {
                List<StoredFile> own = part.Files.Select(_ => left.Dequeue()).ToList();
                if (part.IsAskedAgain)
                {
                    again.Add((part, own));
                    continue;
                }

                DeliverableForm form = FormOf(part, task);
                form.Files = (await attachments.AttachAsync(unsent, own, cancellationToken)).Select(id => new DeliverableFile(id)).ToList();
                forms.Add(form);
            }

            if (forms.Count > 0 || again.Count == 0)
                await reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = task.Id, Deliverables = forms, Note = request.Note ?? string.Empty }, cancellationToken);

            foreach ((Part part, IReadOnlyList<StoredFile> own) in again)
            {
                long deliverableId = part.Item.DeliverableId!.Value;
                await reviews.ResubmitAsync(new ResubmitForm { TaskId = task.Id, DeliverableId = deliverableId, Link = part.Asked.Link, Note = request.Note ?? string.Empty }, cancellationToken);
                int round = task.Review!.Deliverables.Single(deliverable => deliverable.Id == deliverableId).Rounds.Max(asked => asked.Number) + 1;
                await attachments.AttachAsync(new AttachmentPlace { TaskId = task.Id, DeliverableId = deliverableId, Round = round }, own, cancellationToken);
            }
        }
    }

    /// <summary>The one of <paramref name="items" /> with <paramref name="id" />.</summary>
    private static ExpectedDeliverableView Require(IReadOnlyList<ExpectedDeliverableView> items, long id) => items.FirstOrDefault(item => item.Id == id) ?? throw new RefusedException(Refusal.UnknownExpectedDeliverable);

    /// <summary>The Expected deliverables of <paramref name="task" />, whose rights are those of somebody who may not change it.</summary>
    private async Task<IReadOnlyList<ExpectedDeliverableView>> ReadItemsAsync(TaskItem task, CancellationToken cancellationToken) => (await list.ReadAsync(task, canChangeTask: false, cancellationToken)).Items;

    /// <summary>Refuses unless somebody is to be asked about each of <paramref name="parts" /> that is left to deliver.</summary>
    private void RequireApprovers(IEnumerable<Part> parts)
    {
        List<AgentNamed> unnamed = parts.Where(part => part is { IsAskedAgain: false, IsPullRequest: false, Item.IsLeftToDeliver: true, Asked.IsAskedOfNamed: false } && ApproverOf(part.Item) is null)
            .Select(part => new AgentNamed(part.Item.Id, part.Item.GoesBy.ForAgent())).ToList();
        if (unnamed.Count > 0)
            throw new ApproverNeededException(unnamed);
    }

    /// <summary>The person or team who would approve <paramref name="item" /> now; null for nobody, and for the caller, whose own work it becomes.</summary>
    private ExpectedApprover? ApproverOf(ExpectedDeliverableView item) => item.ApproverNow is { Who: var who } && who.PersonId != actor.RequirePersonId() ? who : null;

    private DeliverableForm FormOf(Part part, TaskDetail task)
    {
        (AgentApprovalItem asked, ExpectedDeliverableView item) = part;
        DeliverableForm form = DeliverableForm.For(item, task.Review);
        form.Link = asked.Link ?? form.Link;
        form.PullRequestUrl = asked.PullRequestUrl ?? form.PullRequestUrl;
        ExpectedApprover? approver = asked.IsAskedOfNamed || part.IsPullRequest ? null : ApproverOf(item);
        form.TeamId = asked.TeamId ?? approver?.TeamId;
        form.ReviewerIds = asked.ReviewerIds ?? (approver?.PersonId is { } personId ? [personId] : []);
        return form;
    }

    /// <summary>What an agent asks about one Expected deliverable, with that as it stands.</summary>
    private sealed record Part(AgentApprovalItem Asked, ExpectedDeliverableView Item)
    {
        public IReadOnlyList<AgentFile> Files => Asked.Files ?? [];

        public bool IsPullRequest => Asked.PullRequestUrl is not null || Item.Kind is { Carries: DeliverableCarries.PullRequest };

        /// <summary>Whether the round that sent it back is asked for again as it was.</summary>
        public bool IsAskedAgain => Item is { State: ExpectedState.SentBack, DeliverableId: not null, Rights.CanAsk: false } && Asked is { IsAskedOfNamed: false, PullRequestUrl: null };
    }
}
