using Hasana.Application.Agents;
using Hasana.Application.Attachments;
using Hasana.Application.Extensions;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Attachments;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.Reviews;
using Hasana.Infrastructure.Tasks;

namespace Hasana.Infrastructure.Agents;

internal sealed class AgentExpectedDeliverableActs(ITaskAccess tasks, IExpectedDeliverableService expected, IExpectedListEdits edits, IExpectedDeliverables list, IExpectedAsks asks, IReviewService reviews, IApprovalRequests approvals, ITaskReviews taskReviews, IAgentAttachments attachments, IWorkChanges changes, IChangeActor actor) : IAgentExpectedDeliverableActs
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
            IReadOnlyList<ExpectedDeliverableView> items = await ReadItemsAsync(task, cancellationToken);
            added = await edits.EditAsync(new AskedListEdit(task.Id, (change.Items ?? []).Select(edit => FormOf(edit, (task.Id, items))).ToList(), change.RemoveIds ?? []), cancellationToken);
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
        if (CheckHandedOver(Require(await ReadItemsAsync(task, cancellationToken), key.Id)) is { } refusal)
            throw new RefusedException(refusal);

        await expected.TakeBackAsync(key, cancellationToken);
    }, cancellationToken);

    public async Task RequestApprovalAsync(AgentApprovalRequest request, CancellationToken cancellationToken)
    {
        AgentList.RequireWithinLimits(
            [new AgentList(nameof(request.Items), request.Items.Count) { Max = ExpectedDeliverable.MAX_PER_TASK }, .. request.Items.Select(item => new AgentList(nameof(item.Files), item.Files?.Count))]);
        await attachments.RequireAsync(UnsentOn(request.TaskId), [], cancellationToken);
        IReadOnlyList<FileIntake> files = await attachments.DecodeAsync(request.Items.SelectMany(item => item.Files ?? []).ToList(), cancellationToken);
        PullRequestReads reads = await ReadPullRequestsAsync(request, cancellationToken);
        await attachments.ChangeWithFilesAsync(files, stored => changes.ChangeTaskAsReaderAsync(request.TaskId, task => AskAsync(new Sending(request, stored, reads), task, cancellationToken), cancellationToken), cancellationToken);
    }

    /// <summary>The one of <paramref name="items" /> with <paramref name="id" />.</summary>
    private static ExpectedDeliverableView Require(IReadOnlyList<ExpectedDeliverableView> items, long id) => items.FirstOrDefault(item => item.Id == id) ?? throw new RefusedException(Refusal.UnknownExpectedDeliverable);

    /// <summary>Why <paramref name="item" /> is not taken back; null when it was handed over.</summary>
    private static Refusal? CheckHandedOver(ExpectedDeliverableView item) => item.State switch
    {
        ExpectedState.Delivered => null,
        ExpectedState.InReview => Refusal.ExpectedDeliverableInReview,
        ExpectedState.NotNeeded => Refusal.ExpectedDeliverableNotNeeded,
        _ => Refusal.ExpectedDeliverableNotHandedOver,
    };

    /// <summary>What <paramref name="edit" /> makes of one of the items of the task <paramref name="on" /> names, or of a new one.</summary>
    private static ExpectedDeliverableForm FormOf(AgentExpectedEdit edit, (long TaskId, IReadOnlyList<ExpectedDeliverableView> Items) on)
    {
        ExpectedDeliverableForm form = edit.Id is { } id ? ExpectedDeliverableForm.From(Require(on.Items, id), on.TaskId) : new ExpectedDeliverableForm { TaskId = on.TaskId };
        edit.Fill(form);
        return form;
    }

    /// <summary>The place of files for a request for approval that is not sent yet.</summary>
    private static AttachmentPlace UnsentOn(long taskId) => new() { TaskId = taskId, IsForReviewRequest = true };

    /// <summary>What GitHub says of the pull requests among what <paramref name="request" /> asks, read without holding the task once nothing else refuses the request.</summary>
    private async Task<PullRequestReads> ReadPullRequestsAsync(AgentApprovalRequest request, CancellationToken cancellationToken)
    {
        TaskItem task = await tasks.RequireReadAsync(request.TaskId, cancellationToken);
        IReadOnlyList<Part> parts = await ReadPartsAsync(request, task, cancellationToken);
        await RequireApproversAsync(task, parts, cancellationToken);
        return await approvals.ReadPullRequestsAsync(AsksOf(request, parts).ToApprovalAsks(), cancellationToken);
    }

    /// <summary>Asks for the approval of what <paramref name="sending" /> names on <paramref name="task" />, with its files in the order they were sent.</summary>
    private async Task AskAsync(Sending sending, TaskItem task, CancellationToken cancellationToken)
    {
        (AgentApprovalRequest request, IReadOnlyList<StoredFile> files, PullRequestReads reads) = sending;
        Queue<StoredFile> left = new(files);
        List<Part> parts = (await ReadPartsAsync(request, task, cancellationToken)).Select(part => part with { Files = (part.Asked.Files ?? []).Select(_ => left.Dequeue()).ToList() }).ToList();
        await RequireApproversAsync(task, parts, cancellationToken);
        PartAsks asked = AsksOf(request, parts);
        foreach ((Part part, DeliverableForm deliverable) in asked.New)
            deliverable.Files = (await attachments.AttachAsync(UnsentOn(request.TaskId), part.Files, cancellationToken)).Select(id => new DeliverableFile(id)).ToList();

        if (asked.ToApprovalAsks().Request is { } form)
            await approvals.RequestApprovalAsync(form, reads, cancellationToken);

        foreach ((Part part, ResubmitForm again) in asked.Again)
        {
            await approvals.ResubmitAsync(again, reads, cancellationToken);
            await attachments.AttachAsync(new AttachmentPlace { TaskId = request.TaskId, DeliverableId = again.DeliverableId, Round = part.SentBack!.Rounds[^1].Number + 1 }, part.Files, cancellationToken);
        }
    }

    /// <summary>What <paramref name="request" /> asks about each of its items, on <paramref name="task" /> as it stands.</summary>
    private async Task<IReadOnlyList<Part>> ReadPartsAsync(AgentApprovalRequest request, TaskItem task, CancellationToken cancellationToken)
    {
        IReadOnlyList<ExpectedDeliverableView> items = (await list.ReadAsync(task, canChangeTask: true, cancellationToken)).Items;
        WorkReviewView? review = await taskReviews.ReadAsync(task, canChange: true, cancellationToken);
        return request.Items.Select(asked => new Part(asked, Require(items, asked.ExpectedId), review)).ToList();
    }

    /// <summary>What <paramref name="parts" /> of <paramref name="request" /> ask, in their order, without their files.</summary>
    private PartAsks AsksOf(AgentApprovalRequest request, IReadOnlyList<Part> parts)
    {
        string note = request.Note ?? string.Empty;
        return new PartAsks(request.TaskId, note)
        {
            New = parts.Where(part => !part.IsAskedAgain).Select(part => (part, FormOf(part))).ToList(),
            Again = parts.Where(part => part.IsAskedAgain).Select(part => (part, new ResubmitForm { TaskId = request.TaskId, DeliverableId = part.SentBack!.Id, Link = part.Asked.Link, Note = note })).ToList(),
        };
    }

    /// <summary>The Expected deliverables of <paramref name="task" />, whose rights are those of somebody who may not change it.</summary>
    private async Task<IReadOnlyList<ExpectedDeliverableView>> ReadItemsAsync(TaskItem task, CancellationToken cancellationToken) => (await list.ReadAsync(task, canChangeTask: false, cancellationToken)).Items;

    /// <summary>Refuses unless somebody is to be asked about each of <paramref name="parts" /> of <paramref name="task" /> that is left to deliver.</summary>
    private async Task RequireApproversAsync(TaskItem task, IReadOnlyList<Part> parts, CancellationToken cancellationToken)
    {
        ReviewedTask? reviewed = parts.Any(part => part.IsAskedAgain) ? new ReviewedTask(task, await taskReviews.FindStateAsync(task, cancellationToken)) : null;
        List<AgentNamed> unnamed = new();
        foreach (Part part in parts.Where(part => part is { IsPullRequest: false, Item.IsLeftToDeliver: true, Asked.IsAskedOfNamed: false }))
        {
            bool hasSomebody = part.IsAskedAgain
                ? await asks.HasSomebodyToAskAgainAsync(new AskingAgain(reviewed!.Value, reviewed.Value.Reviews.Work!.Deliverables.Single(deliverable => deliverable.Id == part.SentBack!.Id), actor.RequirePersonId()), cancellationToken)
                : part.SentBack is not { CanResubmit: false } && ApproverOf(part.Item) is not null;
            if (!hasSomebody)
                unnamed.Add(new AgentNamed(part.Item.Id, part.Item.GoesBy.ForAgent()));
        }

        if (unnamed.Count > 0)
            throw new ApproverNeededException(unnamed);
    }

    /// <summary>The person or team who would approve <paramref name="item" /> now; null for nobody and for the caller.</summary>
    private ExpectedApprover? ApproverOf(ExpectedDeliverableView item) => item.ApproverNow is { Who: var who } && who.PersonId != actor.RequirePersonId() ? who : null;

    private DeliverableForm FormOf(Part part)
    {
        (AgentApprovalItem asked, ExpectedDeliverableView item, WorkReviewView? review) = part;
        DeliverableForm form = DeliverableForm.For(item, review);
        form.Link = asked.Link ?? form.Link;
        form.PullRequestUrl = asked.PullRequestUrl ?? form.PullRequestUrl;
        ExpectedApprover? approver = asked.IsAskedOfNamed || part.IsPullRequest ? null : ApproverOf(item);
        form.TeamId = asked.TeamId ?? approver?.TeamId;
        form.ReviewerIds = asked.ReviewerIds ?? (approver?.PersonId is { } personId ? [personId] : []);
        return form;
    }

    /// <summary>What an agent asks about one Expected deliverable, with that as it stands and the review of its task, null for none.</summary>
    private sealed record Part(AgentApprovalItem Asked, ExpectedDeliverableView Item, WorkReviewView? Review)
    {
        public IReadOnlyList<StoredFile> Files { get; init; } = [];

        /// <summary>The Deliverable its review sent back; null for none.</summary>
        public DeliverableView? SentBack => Item.State == ExpectedState.SentBack ? Review?.Deliverables.FirstOrDefault(deliverable => deliverable.Id == Item.DeliverableId) : null;

        public bool IsPullRequest => Asked.PullRequestUrl is not null || Item.Kind is { Carries: DeliverableCarries.PullRequest };

        /// <summary>Whether the round that sent it back is asked for again as it was.</summary>
        public bool IsAskedAgain => !Item.Rights.CanAsk && SentBack is { CanResubmit: true } && Asked is { IsAskedOfNamed: false, PullRequestUrl: null };
    }

    /// <summary>What a request with <paramref name="Note" /> asks about a task, each form with the part it is for.</summary>
    private sealed record PartAsks(long TaskId, string Note)
    {
        /// <summary>What is asked with one request for approval.</summary>
        public required IReadOnlyList<(Part Part, DeliverableForm Form)> New { get; init; }

        /// <summary>The new rounds asked of what was sent back.</summary>
        public required IReadOnlyList<(Part Part, ResubmitForm Form)> Again { get; init; }

        public ApprovalAsks ToApprovalAsks() => new(
            TaskId,
            New.Count > 0 ? new RequestApprovalForm { TaskId = TaskId, Deliverables = New.Select(ask => ask.Form).ToList(), Note = Note } : null,
            Again.Select(ask => ask.Form).ToList());
    }

    /// <summary>A request with its files as stored and what GitHub said of its pull requests.</summary>
    private readonly record struct Sending(AgentApprovalRequest Request, IReadOnlyList<StoredFile> Files, PullRequestReads Reads);
}
