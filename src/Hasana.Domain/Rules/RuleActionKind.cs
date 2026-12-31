namespace Hasana.Domain.Rules;

/// <summary>What a <see cref="RuleAction" /> does for the task that started its Rule.</summary>
public enum RuleActionKind
{
    /// <summary>Moves the task to a section of the Rule's project.</summary>
    MoveToSection,

    /// <summary>Sets the task's status.</summary>
    SetStatus,

    /// <summary>Assigns the task to a person, or sends it to a team's Intake.</summary>
    Assign,

    /// <summary>Adds a comment to the task.</summary>
    AddComment,

    /// <summary>Makes people follow the task.</summary>
    AddFollowers,

    /// <summary>Sets a Custom field of a project of the task.</summary>
    SetField,

    /// <summary>Clears a Custom field of a project of the task.</summary>
    ClearField,

    /// <summary>Adds a Tag to the task.</summary>
    AddTag,

    /// <summary>Removes a Tag from the task.</summary>
    RemoveTag,

    /// <summary>Sets one of the task's dates, or moves it.</summary>
    SetDate,

    /// <summary>Clears one of the task's dates.</summary>
    ClearDate,

    /// <summary>Adds the task to another project of the same team.</summary>
    AddToProject,

    /// <summary>Removes the task from the Rule's project.</summary>
    RemoveFromProject,

    /// <summary>Adds subtasks to the task.</summary>
    AddSubtasks,

    /// <summary>Makes a separate task in a project of the same team, related to the task.</summary>
    CreateTask,

    /// <summary>Forwards the task to another team's Intake.</summary>
    Forward,

    /// <summary>Asks the task's Requester a question.</summary>
    AskRequester,

    /// <summary>Moves the task to one of the sections of the Rule's person on their My Tasks.</summary>
    MoveToMySection,

    /// <summary>Moves the task to Recently assigned on the My Tasks of the Rule's person.</summary>
    MoveToRecent,

    /// <summary>Adds Expected deliverables to the task.</summary>
    AddExpected,
}
