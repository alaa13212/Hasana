namespace Hasana.Domain.Inbox;

/// <summary>What an Inbox item is about, as far as its standing goes.</summary>
public enum InboxSubject
{
    /// <summary>Nothing its standing follows.</summary>
    None,

    /// <summary>Review rounds.</summary>
    Review,

    /// <summary>Decision rounds.</summary>
    Decision,

    /// <summary>The assignment of the task.</summary>
    Assignment,

    /// <summary>The task's place in an Intake.</summary>
    Intake,

    /// <summary>The Status update the project owes.</summary>
    StatusUpdate,

    /// <summary>A Wizard round.</summary>
    WizardRound,

    /// <summary>What a goal asks of its owner: the Status update it owes or closing it as its Goal period ends.</summary>
    GoalReminder,

    /// <summary>The date of a Milestone.</summary>
    Milestone,

    /// <summary>The Target finish of a project.</summary>
    TargetFinish,

    /// <summary>The Due date of a task of the reader's.</summary>
    DueDate,

    /// <summary>A task the reader asked for, now with an assignee.</summary>
    Request,

    /// <summary>Whether a Rule works.</summary>
    Rule,

    /// <summary>Whether a Daily check can run.</summary>
    DailyCheck,
}
