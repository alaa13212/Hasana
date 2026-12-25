using Hasana.Application.Intake;
using Hasana.Application.Likes;
using Hasana.Application.Projects;
using Hasana.Application.Tasks;
using Hasana.Domain.Likes;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Localisation;
using Hasana.Server.Client.Undo;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Shortcuts;

/// <summary><see cref="IQuickTaskActions" /> through the services a click in the pane calls.</summary>
internal sealed class QuickTaskActions(
    ITaskService tasks,
    IIntakeService intake,
    IFollowerService followers,
    ILikeService likes,
    IUndoOffers undoOffers,
    IUndoableAssignments assignments,
    IBrowserClipboard clipboard,
    IShortcuts shortcuts,
    NavigationManager navigation,
    IStringLocalizer<Strings> localizer) : IQuickTaskActions
{
    public Task RunAsync(TaskAction action, TaskStanding standing)
    {
        TaskDetail task = standing.Task;
        return action switch
        {
            { StatusOf: { } statusOf } => undoOffers.SetStatusAsync(tasks, StatusRequest.From(task, statusOf(standing))),
            { Shortcut: Shortcut.AssignToMe } when task.Triage.CanClaim => intake.ClaimAsync(task.Id, CancellationToken.None),
            { Shortcut: Shortcut.AssignToMe } => assignments.AssignAsync(task.Name, standing.OwnChoice!.Value.FormFor(task.Id)),
            { Shortcut: Shortcut.FollowTask } when task.IsFollowing => followers.UnfollowTaskAsync(task.Id, CancellationToken.None),
            { Shortcut: Shortcut.FollowTask } => followers.FollowTaskAsync(task.Id, CancellationToken.None),
            { Shortcut: Shortcut.LikeTask } => likes.SetLikeAsync(new LikeForm { Kind = LikedKind.Task, ItemId = task.Id, IsLiked = !task.Likes.IsLiked }, CancellationToken.None),
            _ when action == TaskAction.MARK_MILESTONE => tasks.SetMilestoneAsync(new MilestoneForm { TaskId = task.Id, IsMilestone = !task.IsMilestone }, CancellationToken.None),
            _ when action == TaskAction.COPY_LINK => CopyLinkAsync(task),
            _ => throw new ArgumentOutOfRangeException(nameof(action), action, null),
        };
    }

    private async Task CopyLinkAsync(TaskDetail task)
    {
        bool isCopied = await clipboard.CopyAsync(navigation.ToAbsoluteUri(ProjectLink.TaskPathOf(task.ProjectId, task.Id)).ToString());
        shortcuts.Say(localizer[isCopied ? "TaskLinkCopied" : "LinksNotCopied"]);
    }
}
