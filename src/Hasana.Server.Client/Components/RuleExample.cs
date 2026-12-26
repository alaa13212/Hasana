namespace Hasana.Server.Client.Components;

/// <summary>A ready Rule offered while a project, an Intake or a person has none.</summary>
public enum RuleExample
{
    /// <summary>A task moved to the last section is set to done.</summary>
    FinishedWork,

    /// <summary>A task still to do is set to in progress on its Start date.</summary>
    StartDate,

    /// <summary>A task added to the project moves to the first section.</summary>
    NewWork,

    /// <summary>A task that lands in the Intake by a form is assigned to one person.</summary>
    FormWork,

    /// <summary>The Requester of a task that lands without a Requested date is asked for one.</summary>
    AskForDate,

    /// <summary>A task that waits past the Triage target is assigned to one person.</summary>
    LongWait,

    /// <summary>A review newly asked of the person moves to their first section.</summary>
    NewReview,

    /// <summary>A task that is due today moves to the person's first section.</summary>
    DueToday,

    /// <summary>A task newly the person's without a Due date moves to their last section.</summary>
    NoDate,
}
