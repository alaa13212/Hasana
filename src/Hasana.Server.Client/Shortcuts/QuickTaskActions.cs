using Hasana.Application.Intake;
using Hasana.Application.Likes;
using Hasana.Application.Tasks;
using Hasana.Domain.Likes;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Undo;

namespace Hasana.Server.Client.Shortcuts;

/// <summary><see cref="IQuickTaskActions" /> through the services a click in the pane calls.</summary>
internal sealed class QuickTaskActions(ITaskService tasks, IIntakeService intake, IFollowerService followers, ILikeService likes, IUndoOffers undoOffers, IUndoableAssignments assignments) : IQuickTaskActions
{
    public Task RunAsync(Shortcut shortcut, TaskStanding standing)
    {
        TaskDetail task = standing.Task;
        return shortcut switch
        {
            Shortcut.CompleteTask => undoOffers.SetStatusAsync(tasks, StatusRequest.From(task, standing.NextStatus)),
            Shortcut.AssignToMe when task.Triage.CanClaim => intake.ClaimAsync(task.Id, CancellationToken.None),
            Shortcut.AssignToMe => assignments.AssignAsync(task.Name, standing.OwnChoice!.Value.FormFor(task.Id)),
            Shortcut.FollowTask when task.IsFollowing => followers.UnfollowTaskAsync(task.Id, CancellationToken.None),
            Shortcut.FollowTask => followers.FollowTaskAsync(task.Id, CancellationToken.None),
            Shortcut.LikeTask => likes.SetLikeAsync(new LikeForm { Kind = LikedKind.Task, ItemId = task.Id, IsLiked = !task.Likes.IsLiked }, CancellationToken.None),
            _ => throw new ArgumentOutOfRangeException(nameof(shortcut), shortcut, null),
        };
    }
}
