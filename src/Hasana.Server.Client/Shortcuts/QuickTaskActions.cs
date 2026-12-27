using Hasana.Application.Likes;
using Hasana.Application.Tasks;
using Hasana.Domain.Likes;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Localisation;
using Hasana.Server.Client.Triage;
using Hasana.Server.Client.Undo;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Shortcuts;

/// <summary><see cref="IQuickTaskActions" /> through the services a click in the pane calls.</summary>
internal sealed class QuickTaskActions(
    ITaskService tasks,
    ITriage triage,
    IFollowerService followers,
    ILikeService likes,
    IUndoOffers undoOffers,
    IUndoableAssignments assignments,
    IUndoableCopies copies,
    IBrowserClipboard clipboard,
    IShortcuts shortcuts,
    NavigationManager navigation,
    IStringLocalizer<Strings> localizer) : IQuickTaskActions
{
    public Task RunAsync(AskedAction asked)
    {
        (TaskAction action, TaskStanding standing) = asked;
        TaskDetail task = standing.Task;
        return action switch
        {
            { StatusOf: { } statusOf } => undoOffers.SetStatusAsync(tasks, StatusRequest.From(task, statusOf(standing)) with { ConfirmAsync = asked.ConfirmAsync }),
            { Shortcut: Shortcut.AssignToMe } when !task.Triage.CanClaim && !task.IsTriageAwaited() => assignments.AssignAsync(new TaskAssignment(task.Name, standing.OwnChoice!.Value.FormFor(task.Id))
            {
                AssigneeName = standing.Candidates.NameOf(standing.OwnChoice.Value),
                ConfirmAsync = asked.ConfirmAsync,
            }),
            _ => SendOnceConfirmedAsync(asked),
        };
    }

    /// <summary>Sends what <paramref name="asked" /> asks for, which offers no Undo.</summary>
    private async Task SendOnceConfirmedAsync(AskedAction asked)
    {
        if (asked.ConfirmAsync is null || await asked.ConfirmAsync())
            await SendAsync(asked.Action, asked.Standing);
    }

    private Task SendAsync(TaskAction action, TaskStanding standing)
    {
        TaskDetail task = standing.Task;
        return action switch
        {
            { Shortcut: Shortcut.AssignToMe } when task.Triage.CanClaim => triage.ClaimAsync(new TriagedTask(task.Id, task.Name), standing.PersonId),
            { Shortcut: Shortcut.AssignToMe } => triage.AcceptAsync(new TriagedTask(task.Id, task.Name), standing.OwnChoice!.Value.FormFor(task.Id)),
            { Shortcut: Shortcut.FollowTask } when task.IsFollowing => followers.UnfollowTaskAsync(task.Id, CancellationToken.None),
            { Shortcut: Shortcut.FollowTask } => followers.FollowTaskAsync(task.Id, CancellationToken.None),
            { Shortcut: Shortcut.LikeTask } => likes.SetLikeAsync(new LikeForm { Kind = LikedKind.Task, ItemId = task.Id, IsLiked = !task.Likes.IsLiked }, CancellationToken.None),
            _ when action.Is(TaskAction.MARK_MILESTONE) => tasks.SetMilestoneAsync(new MilestoneForm { TaskId = task.Id, IsMilestone = !task.IsMilestone }, CancellationToken.None),
            _ when action.Is(TaskAction.DUPLICATE) => copies.DuplicateAsync(task),
            _ when action.Is(TaskAction.COPY_LINK) => CopyLinkAsync(task),
            _ => throw new ArgumentOutOfRangeException(nameof(action), action, null),
        };
    }

    private async Task CopyLinkAsync(TaskDetail task)
    {
        bool isCopied = await clipboard.CopyAsync(navigation.TaskAddressOf(task));
        shortcuts.Say(localizer[isCopied ? "TaskLinkCopied" : "LinksNotCopied"]);
    }
}
