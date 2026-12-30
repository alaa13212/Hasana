using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Forms;
using Hasana.Server.Client.TaskTemplates;

namespace Hasana.Server.Client.Shortcuts;

/// <summary>An action on one task that a Shortcut or the Command palette runs, its key in <see cref="Localisation.Strings" /> as the task stands, and who may take it.</summary>
public sealed record TaskAction(Func<TaskStanding, string> NameKeyOf, Func<TaskStanding, bool> IsAllowed)
{
    /// <summary>Copies the address of the task.</summary>
    public static readonly TaskAction COPY_LINK = new("CopyTaskLink", _ => true) { FixedNameKey = "CopyTaskLink", IsToldBy = _ => true, Group = ActGroup.Copies, Icon = IconName.Link };

    /// <summary>Marks the task as a milestone, or takes the mark off.</summary>
    public static readonly TaskAction MARK_MILESTONE = new(standing => standing.Task.IsMilestone ? "UnmarkMilestone" : "MarkMilestone", standing => standing.Task.CanMarkMilestone) { Group = ActGroup.Others, Icon = IconName.Milestone };

    /// <summary>Makes a copy of the task right after it.</summary>
    public static readonly TaskAction DUPLICATE = new("DuplicateTask", standing => standing.Task.CanDuplicate) { Group = ActGroup.Copies, Icon = IconName.Copy };

    /// <summary>Opens the form for a verdict on the review that waits for the person.</summary>
    public static readonly TaskAction GIVE_VERDICT = new("GiveVerdict", standing => standing.AnswerableDeliverableId is not null) { Icon = IconName.Checks, ControlId = GiveVerdict.FIELD_ID };

    /// <summary>Opens the form for the decision that waits for the person.</summary>
    public static readonly TaskAction GIVE_DECISION = new("GiveDecision", standing => standing.AnswerableDecisionId is not null) { Icon = IconName.Decision, ControlId = GiveDecision.FIELD_ID };

    /// <summary>Every action on a task, in the order the Command palette and the menu of a row list them.</summary>
    public static readonly IReadOnlyList<TaskAction> ALL =
    [
        GIVE_VERDICT,
        GIVE_DECISION,
        new("AcceptTask", standing => standing.Task.Triage.CanTriage && standing.Candidates.People.Count > 0) { Icon = IconName.Check, ControlId = OpenerOf(TaskTriage.ACCEPT_ID) },
        new(Shortcuts.Shortcut.CompleteTask, standing => standing.CanComplete)
        {
            NameKeyOf = standing => standing.NextStatus == WorkStatus.Done ? "MarkComplete" : "ReopenTask",
            IsToldBy = _ => true,
            Icon = IconName.Check,
            StatusOf = standing => standing.NextStatus,
            ReasonKeyAgainst = standing => standing.HeldByReview is { } held ? EnumStringExtensions.KeyOf(held) : null,
        },
        new("MarkInProgress", standing => standing.CanStart) { IsToldBy = _ => true, Icon = IconName.Clock, StatusOf = _ => WorkStatus.InProgress },
        new("MarkNotStarted", standing => standing.CanStop) { IsToldBy = _ => true, Icon = IconName.ArrowBackUp, StatusOf = _ => WorkStatus.ToDo },
        new(Shortcuts.Shortcut.AssignTask, standing => standing.Task.CanAssign) { IsToldBy = told => told.Rights is not null, Icon = IconName.Person, ControlId = TaskPane.ASSIGNEE_ID, RowControlOf = taskId => $"{TaskAssigneeCell.ID_PREFIX}{taskId}" },
        new(Shortcuts.Shortcut.AssignToMe, standing => standing.CanTakeOn)
        {
            NameKeyOf = standing => standing.Task.Triage.CanClaim ? "Claim" : "AssignToMe",
            Icon = IconName.Person,
            ReasonKeyAgainst = standing => standing.IsOwn ? "TaskAlreadyYours" : null,
        },
        new(Shortcuts.Shortcut.SetTaskDates, standing => standing.Task.CanEditDueDate) { IsToldBy = told => told.Rights is not null, Icon = IconName.Calendar, ControlId = TaskDates.DUE_DATE_ID, RowControlOf = taskId => $"{TaskDueCell.ID_PREFIX}{taskId}" },
        new(Shortcuts.Shortcut.AskRequester, standing => standing.Task is { Triage.CanTriage: true, Requester: not null }) { NameKeyOf = _ => "AskRequester", Group = ActGroup.Triage, Icon = IconName.Quote, ControlId = OpenerOf(TaskTriage.ASK_ID) },
        new(Shortcuts.Shortcut.ForwardTask, standing => standing.Task.Triage.CanTriage) { NameKeyOf = _ => "Forward", Group = ActGroup.Triage, Icon = IconName.Exchange, ControlId = TaskTriage.FORWARD_ID },
        new(Shortcuts.Shortcut.MergeTask, standing => standing.Task.Triage.CanTriage) { NameKeyOf = _ => "MergeDuplicate", Group = ActGroup.Triage, Icon = IconName.Checks, ControlId = TaskTriage.MERGE_ID },
        new(Shortcuts.Shortcut.DeclineTask, standing => standing.Task.Triage.CanTriage) { NameKeyOf = _ => "Decline", Group = ActGroup.Triage, Icon = IconName.Close, ControlId = OpenerOf(TaskTriage.DECLINE_ID) },
        new(Shortcuts.Shortcut.CommentOnTask, _ => true) { FixedNameKey = EnumStringExtensions.KeyOf(Shortcuts.Shortcut.CommentOnTask), IsToldBy = _ => true, Group = ActGroup.Contents, Icon = IconName.Quote, ControlId = CommentComposer.FIELD_ID },
        new(Shortcuts.Shortcut.AddSubtask, standing => standing.Task.CanEdit) { IsToldBy = _ => true, Group = ActGroup.Contents, Icon = IconName.Subtask, ControlId = AddSubtask.FIELD_ID },
        new(Shortcuts.Shortcut.AddSubtaskSection, standing => standing.Task.CanEdit) { Group = ActGroup.Contents, Icon = IconName.LayoutList, ControlId = SubtaskList.NEW_SECTION_ID, IsForOpenTaskOnly = true },
        new(Shortcuts.Shortcut.DescribeTask, standing => standing.Task.CanEdit) { IsToldBy = _ => true, IsInRowMenu = false, Group = ActGroup.Contents, Icon = IconName.Pencil, ControlId = TaskDescription.FIELD_ID },
        new(Shortcuts.Shortcut.TagTask, standing => standing.Task.CanEdit) { IsToldBy = _ => true, Group = ActGroup.Contents, Icon = IconName.Bookmark, ControlId = TaskTags.PICKER_ID },
        new(Shortcuts.Shortcut.AddToProject, standing => standing.Task.CanAddToProject) { Group = ActGroup.Contents, Icon = IconName.Projects, ControlId = TaskProjects.ADD_ID },
        new(Shortcuts.Shortcut.LikeTask, _ => true) { NameKeyOf = standing => standing.Task.Likes.IsLiked ? "TakeLikeBack" : "Like", IsToldBy = _ => true, Group = ActGroup.Others, Icon = IconName.ThumbUp },
        new(Shortcuts.Shortcut.FollowTask, standing => standing.Task.IsFollowing || standing.Task.CanFollow) { NameKeyOf = standing => standing.Task.IsFollowing ? "Unfollow" : "Follow", Group = ActGroup.Others, Icon = IconName.Bell },
        new("RequestApproval", standing => RequestApproval.IsOfferedFor(standing.Task)) { NameKeyOf = standing => RequestApproval.NameKeyOf(standing.Task), IsToldBy = told => !told.Row.IsReviewed, Group = ActGroup.Others, Icon = IconName.Checks, ControlId = OpenerOf(RequestApproval.ID), MenuId = TaskPane.MENU_ID },
        new(Shortcuts.Shortcut.HandOffTask, standing => standing.CanHandOff) { Group = ActGroup.Others, Icon = IconName.Exchange, ControlId = OpenerOf(TaskPane.HAND_OFF_ID), MenuId = TaskPane.MENU_ID },
        new("ReturnToIntake", standing => standing.Task.CanReturn) { Group = ActGroup.Others, Icon = IconName.ArrowBackUp, ControlId = OpenerOf(TaskPane.RETURN_ID), MenuId = TaskPane.MENU_ID },
        MARK_MILESTONE,
        COPY_LINK,
        DUPLICATE,
        new("SaveAsTemplate", standing => standing.CanSaveAsTemplate) { Group = ActGroup.Copies, Icon = IconName.Copy, ControlId = OpenerOf(SaveTaskAsTemplateDialog.ID), MenuId = TaskPane.MENU_ID },
        new("DeleteTask", standing => standing.Task.CanDelete) { Group = ActGroup.Removal, Icon = IconName.Trash, ControlId = TaskPane.DELETE_ID, MenuId = TaskPane.MENU_ID },
    ];

    /// <summary>The Shortcut that runs the action; null for one without a key.</summary>
    public Shortcut? Shortcut { get; private init; }

    public IconName Icon { get; init; }

    public ActGroup Group { get; init; }

    /// <summary>Whether the menu of a row lists the action.</summary>
    public bool IsInRowMenu { get; init; } = true;

    /// <summary>The element id of the control in the row of the task with an id that asks what the action needs; null for an action no row asks about.</summary>
    public Func<long, string>? RowControlOf { get; init; }

    /// <summary>The element id of the pane's own control that the action opens for the person's answer; null for an action that asks for none.</summary>
    public string? ControlId { get; init; }

    /// <summary>The element id of the pane's menu that holds the control; null for one that stands in the pane itself.</summary>
    public string? MenuId { get; init; }

    /// <summary>The status the action moves the task to; null for an action that sets none.</summary>
    public Func<TaskStanding, WorkStatus>? StatusOf { get; init; }

    /// <summary>Whether the action does nothing for a highlighted row that is not selected while no task is open.</summary>
    public bool IsForOpenTaskOnly { get; init; }

    /// <summary>Whether the row of a task that does not tell everything still tells if the action is allowed.</summary>
    public Func<ToldTask, bool> IsToldBy { get; init; } = _ => false;

    /// <summary>The key of the action's name when every task allows it, whatever the row tells; null for one that depends on the task.</summary>
    public string? FixedNameKey { get; init; }

    /// <summary>The key of the words for why the task does not allow the action; null for one that is just not the person's.</summary>
    public Func<TaskStanding, string?> ReasonKeyAgainst { get; init; } = _ => null;

    private TaskAction(string nameKey, Func<TaskStanding, bool> isAllowed) : this(_ => nameKey, isAllowed)
    {
    }

    private TaskAction(Shortcut shortcut, Func<TaskStanding, bool> isAllowed) : this(EnumStringExtensions.KeyOf(shortcut), isAllowed) => Shortcut = shortcut;

    /// <summary>The action <paramref name="shortcut" /> runs; null when it runs none on a task.</summary>
    public static TaskAction? Of(Shortcut shortcut) => ALL.FirstOrDefault(action => action.Shortcut == shortcut);

    /// <summary>Whether this is <paramref name="other" />, offered by a name or not.</summary>
    public bool Is(TaskAction other) => NameKeyOf == other.NameKeyOf;

    /// <summary>Whether <paramref name="told" /> tells if the action is allowed, before the task is read.</summary>
    public bool IsKnownFrom(ToldTask told) => told.IsWhole || IsToldBy(told);

    /// <summary>The action as <paramref name="standing" /> names it, not allowed once the task stands so that it has another name.</summary>
    public TaskAction NamedFor(TaskStanding standing)
    {
        string nameKey = NameKeyOf(standing);
        return this with
        {
            IsAllowed = now => IsAllowed(now) && NameKeyOf(now) == nameKey,
            ReasonKeyAgainst = now => NameKeyOf(now) == nameKey ? ReasonKeyAgainst(now) : "TaskChangedSince",
        };
    }

    private static string OpenerOf(string dialogId) => FormDialog<object>.OpenIdOf(dialogId);
}
