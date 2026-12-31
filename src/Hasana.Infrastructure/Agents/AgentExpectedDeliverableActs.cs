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

internal sealed class AgentExpectedDeliverableActs(ITaskService tasks, IExpectedDeliverableService expected, IExpectedListEdits edits, IExpectedDeliverables list, IExpectedAsks asks, IReviewService reviews, ITaskReviews taskReviews, IAgentAttachments attachments, IWorkChanges changes, IChangeActor actor) : IAgentExpectedDeliverableActs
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
        if (request.Items.All(item => item is { PullRequestUrl: not null, Files: null or [] }))
        {
            await reviews.RequestApprovalAsync(FormOf(request, request.Items.Select(PullRequestFormOf).ToList()), cancellationToken);
            return;
        }

        if (request.Items.All(item => item.Files is null or []) && await ReadPullRequestsAsync(request, cancellationToken) is { } pullRequests)
        {
            await SendAsync(request, pullRequests, cancellationToken);
            return;
        }

        IReadOnlyList<FileIntake> files = await attachments.DecodeAsync(request.Items.SelectMany(item => item.Files ?? []).ToList(), cancellationToken);
        await attachments.ChangeWithFilesAsync(files, stored => changes.ChangeTaskAsReaderAsync(request.TaskId, task => AskAsync((request, stored), task, cancellationToken), cancellationToken), cancellationToken);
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

    private static RequestApprovalForm FormOf(AgentApprovalRequest request, List<DeliverableForm> deliverables) => new() { TaskId = request.TaskId, Deliverables = deliverables, Note = request.Note ?? string.Empty };

    private static DeliverableForm PullRequestFormOf(AgentApprovalItem asked) =>
        new() { ExpectedId = asked.ExpectedId, IsPullRequestKind = true, PullRequestUrl = asked.PullRequestUrl!, Link = asked.Link ?? string.Empty, TeamId = asked.TeamId, ReviewerIds = asked.ReviewerIds ?? [] };

    /// <summary>Asks for the approval of what <paramref name="sent" /> names on <paramref name="task" />, with its files in the order they were sent.</summary>
    private async Task AskAsync((AgentApprovalRequest Request, IReadOnlyList<StoredFile> Files) sent, TaskItem task, CancellationToken cancellationToken)
    {
        AgentApprovalRequest request = sent.Request;
        IReadOnlyList<ExpectedDeliverableView> items = (await list.ReadAsync(task, canChangeTask: true, cancellationToken)).Items;
        WorkReviewView? review = await taskReviews.ReadAsync(task, canChange: true, cancellationToken);
        Queue<StoredFile> left = new(sent.Files);
        List<Part> parts = request.Items.Select(asked => new Part(asked, Require(items, asked.ExpectedId), review) { Files = (asked.Files ?? []).Select(_ => left.Dequeue()).ToList() }).ToList();
        await RequireApproversAsync(task, parts, cancellationToken);
        await SendAsync(request, parts, cancellationToken);
    }

    /// <summary>What <paramref name="request" /> asks, read without holding the task, when it is all about pull requests and one call sends it; null when it is not.</summary>
    private async Task<IReadOnlyList<Part>?> ReadPullRequestsAsync(AgentApprovalRequest request, CancellationToken cancellationToken)
    {
        TaskDetail detail = await tasks.GetTaskAsync(request.TaskId, cancellationToken);
        List<Part> parts = request.Items.Select(asked => new Part(asked, Require(detail.Expected.Items, asked.ExpectedId), detail.Review)).ToList();
        return parts.All(part => part.IsPullRequest) && (parts.Count == 1 || !parts.Any(part => part.IsAskedAgain)) ? parts : null;
    }

    /// <summary>Sends <paramref name="parts" /> of <paramref name="request" /> with their files.</summary>
    private async Task SendAsync(AgentApprovalRequest request, IReadOnlyList<Part> parts, CancellationToken cancellationToken)
    {
        List<DeliverableForm> forms = new();
        foreach (Part part in parts.Where(part => !part.IsAskedAgain))
        {
            DeliverableForm form = FormOf(part);
            form.Files = (await attachments.AttachAsync(UnsentOn(request.TaskId), part.Files, cancellationToken)).Select(id => new DeliverableFile(id)).ToList();
            forms.Add(form);
        }

        if (forms.Count > 0)
            await reviews.RequestApprovalAsync(FormOf(request, forms), cancellationToken);

        foreach (Part part in parts.Where(part => part.IsAskedAgain))
        {
            DeliverableView sentBack = part.SentBack!;
            await reviews.ResubmitAsync(new ResubmitForm { TaskId = request.TaskId, DeliverableId = sentBack.Id, Link = part.Asked.Link, Note = request.Note ?? string.Empty }, cancellationToken);
            await attachments.AttachAsync(new AttachmentPlace { TaskId = request.TaskId, DeliverableId = sentBack.Id, Round = sentBack.Rounds[^1].Number + 1 }, part.Files, cancellationToken);
        }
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
}
