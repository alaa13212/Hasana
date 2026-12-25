using Hasana.Server.Client.Components;
using Hasana.Server.Client.Extensions;

namespace Hasana.Server.Client.Shortcuts;

/// <summary>An action on one task that a Shortcut runs, and who may take it.</summary>
public sealed record TaskAction(Shortcut Shortcut, Func<TaskStanding, bool> IsAllowed)
{
    /// <summary>Every action on a task that has a key.</summary>
    public static readonly IReadOnlyList<TaskAction> ALL =
    [
        new(Shortcut.CompleteTask, standing => standing.CanComplete) { ReasonKeyAgainst = standing => standing.HeldByReview is { } held ? EnumStringExtensions.KeyOf(held) : null },
        new(Shortcut.AssignTask, standing => standing.Task.CanAssign) { ControlId = TaskPane.ASSIGNEE_ID },
        new(Shortcut.AssignToMe, standing => standing.CanTakeOn) { ReasonKeyAgainst = standing => standing.IsOwn ? "TaskAlreadyYours" : null },
        new(Shortcut.SetTaskDates, standing => standing.Task.CanEditDueDate) { ControlId = TaskDates.DUE_DATE_ID },
        new(Shortcut.DescribeTask, standing => standing.Task.CanEdit) { ControlId = TaskDescription.FIELD_ID },
        new(Shortcut.CommentOnTask, _ => true) { ControlId = CommentComposer.FIELD_ID },
        new(Shortcut.AddSubtask, standing => standing.Task.CanEdit) { ControlId = AddSubtask.FIELD_ID },
        new(Shortcut.AddSubtaskSection, standing => standing.Task.CanEdit) { ControlId = SubtaskList.NEW_SECTION_ID, IsForOpenTaskOnly = true },
        new(Shortcut.TagTask, standing => standing.Task.CanEdit) { ControlId = TaskTags.PICKER_ID },
        new(Shortcut.AddToProject, standing => standing.Task.CanAddToProject) { ControlId = TaskProjects.ADD_ID },
        new(Shortcut.FollowTask, standing => standing.Task.IsFollowing || standing.Task.CanFollow),
        new(Shortcut.LikeTask, _ => true),
        new(Shortcut.HandOffTask, standing => standing.CanHandOff) { ControlId = TaskPane.HAND_OFF_ID },
    ];

    /// <summary>The element id of the pane's own control that the action opens for the person's answer; null for an action that asks for none.</summary>
    public string? ControlId { get; init; }

    /// <summary>Whether the action does nothing for a highlighted row while no task is open.</summary>
    public bool IsForOpenTaskOnly { get; init; }

    /// <summary>The key of the words for why the task does not allow the action; null for one that is just not the person's.</summary>
    public Func<TaskStanding, string?> ReasonKeyAgainst { get; init; } = _ => null;

    /// <summary>The action <paramref name="shortcut" /> runs; null when it runs none on a task.</summary>
    public static TaskAction? Of(Shortcut shortcut) => ALL.FirstOrDefault(action => action.Shortcut == shortcut);
}
