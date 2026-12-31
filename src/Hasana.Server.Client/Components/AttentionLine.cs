using Hasana.Application.Intake;
using Hasana.Application.MyWork;
using Hasana.Application.Projects;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Localisation;
using Hasana.Server.Client.Pages;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Components;

/// <summary>One thing Home lists for the person to see to: its element id, its name, where it opens, and what it is to them.</summary>
public sealed record AttentionLine(string Id, string Name, string Href, string What)
{
    /// <summary>What kind of action this line represents.</summary>
    public AttentionKind Kind { get; private init; } = AttentionKind.Task;

    /// <summary>The icon that stands before it; its task's tick stands there instead when it is the person's own task.</summary>
    public IconName Icon { get; private init; } = IconName.Check;

    /// <summary>The id of the task it is about; null for none.</summary>
    public long? TaskId { get; private init; }

    /// <summary>Whether it is a task assigned to the person, rather than an answer, a request or a Status update asked of them.</summary>
    public bool IsOwnTask { get; private init; }

    /// <summary>The day the person's own task starts; null when it has none.</summary>
    public DateOnly? StartDate { get; private init; }

    /// <summary>The date it is wanted by; null when it has none.</summary>
    public DateOnly? DueDate { get; private init; }

    /// <summary>Whether <see cref="DueDate" /> is when a Requester needs the work, not when the person owes it.</summary>
    public bool IsRequestedDate { get; private init; }

    public bool IsLate { get; private init; }

    /// <summary>The team whose Intake it waits in; null for none.</summary>
    public string? TeamName { get; private init; }

    /// <summary>The person's own task and what it waits on; null for a line of anything else.</summary>
    public WaitingTask? Waiting { get; private init; }

    /// <summary>The element id of its link.</summary>
    public string LinkId => $"{Id}-open";

    /// <summary>The line of a task late or due today.</summary>
    public static AttentionLine From(TodayTask task, IStringLocalizer<Strings> localizer) =>
        new($"today-task-{task.TaskId}", task.Name, Home.PathOf(task.TaskId), localizer[WhatOf(task)])
        {
            TaskId = task.TaskId,
            IsOwnTask = true,
            StartDate = task.StartDate,
            DueDate = task.DueDate,
            IsLate = task.IsLate,
        };

    /// <summary>The line of the answers of one kind owed on a task, the soonest due today, overdue or without a date.</summary>
    public static AttentionLine From(TodayAnswer answer, IStringLocalizer<Strings> localizer) =>
        OwedNext(answer.OnTask, localizer) with { Id = $"today-{KeyOf(answer.OnTask)}", IsLate = answer.IsLate };

    /// <summary>The line of an Intake item past the Triage target.</summary>
    public static AttentionLine From(TodayIntakeItem item, IStringLocalizer<Strings> localizer) =>
        new($"today-intake-{item.TaskId}", item.Name, IntakePage.PathOf(item.TeamId, item.TaskId), localizer["TodayIntake"])
        {
            Kind = AttentionKind.Intake,
            Icon = IconName.Inbox,
            IsLate = true,
            TeamName = item.TeamName,
        };

    /// <summary>The line of a Status update due today or late.</summary>
    public static AttentionLine From(TodayStatusUpdate owed, IStringLocalizer<Strings> localizer) =>
        new($"today-status-{owed.ProjectId}", owed.ProjectName, ProjectLink.NewStatusUpdatePathOf(owed.ProjectId), localizer[owed.IsLate ? "TodayStatusUpdateLate" : "TodayStatusUpdateDue"])
        {
            Kind = AttentionKind.StatusUpdate,
            Icon = IconName.Pencil,
            DueDate = owed.DueDate,
            IsLate = owed.IsLate,
        };

    /// <summary>The line of the answers of one kind owed on a task, the soonest after today.</summary>
    public static AttentionLine OwedNext(OwedOnTask answers, IStringLocalizer<Strings> localizer) =>
        new($"next-{KeyOf(answers)}", answers.Name, Home.PathOf(answers.TaskId), localizer.Owed(answers.Owed))
        {
            Kind = KindOf(answers.Owed.Kind),
            Icon = answers.Owed.Kind.IconOf(),
            TaskId = answers.TaskId,
            DueDate = answers.Owed.DueDate,
        };

    /// <summary>The line of a task assigned to the person that is not due yet; the dates of a paused one are left out.</summary>
    public static AttentionLine AssignedNext(MyTaskRow row, IStringLocalizer<Strings> localizer) =>
        new($"next-task-{row.Task.Id}", row.Task.Name, Home.PathOf(row.Task.Id), localizer[row.Task.IsMilestone ? "UpNextMilestone" : "UpNextTask"])
        {
            TaskId = row.Task.Id,
            IsOwnTask = true,
            StartDate = row.Task.IsPaused ? null : row.Task.StartDate,
            DueDate = row.Task.IsPaused ? null : row.Task.DueDate,
        };

    /// <summary>The line of a task of the person's that waits on others.</summary>
    public static AttentionLine WaitingOn(WaitingTask waiting, IStringLocalizer<Strings> localizer) =>
        new($"waiting-task-{waiting.Row.Task.Id}", waiting.Row.Task.Name, Home.PathOf(waiting.Row.Task.Id), localizer["WaitingOnOthers"])
        {
            Kind = AttentionKind.Waiting,
            TaskId = waiting.Row.Task.Id,
            IsOwnTask = true,
            Waiting = waiting,
        };

    /// <summary>The lines of the tasks waiting in the Intake of <paramref name="group" />.</summary>
    public static IEnumerable<AttentionLine> IntakeNext(IntakeGroup group, IStringLocalizer<Strings> localizer) =>
        group.Tasks.Select(row => new AttentionLine($"next-intake-{row.Id}", row.Name, IntakePage.PathOf(group.TeamId, row.Id), localizer["UpNextIntake"])
        {
            Kind = AttentionKind.Intake,
            Icon = IconName.Inbox,
            DueDate = row.RequestedDate,
            IsRequestedDate = true,
            TeamName = group.TeamName,
        });

    /// <summary>Whether it opens the pane of the task <paramref name="taskId" />.</summary>
    public bool Opens(long taskId) => Href == Home.PathOf(taskId);

    private static string WhatOf(TodayTask task) => (task.IsMilestone, task.IsLate) switch
    {
        (true, true) => "TodayLateMilestone",
        (true, false) => "TodayDueMilestone",
        (false, true) => "TodayLateTask",
        _ => "TodayDueTask",
    };

    private static AttentionKind KindOf(OwedKind kind) => kind switch
    {
        OwedKind.Review => AttentionKind.Review,
        OwedKind.Decision => AttentionKind.Decision,
        OwedKind.WizardRound => AttentionKind.WizardRound,
        OwedKind.StalledAsk => AttentionKind.StalledAsk,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "No attention kind matches this owed kind."),
    };

    private static string KeyOf(OwedOnTask answers) => $"{answers.Owed.Kind.ToString().ToLowerInvariant()}-{answers.TaskId}";
}
