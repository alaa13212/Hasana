namespace Hasana.Domain.Activity;

/// <summary>What item a task activity entry names, governing who may see it.</summary>
public enum ActivityTarget
{
    /// <summary>The task itself, visible to every reader of the task.</summary>
    Task,

    /// <summary>A person, visible to every reader of the task.</summary>
    Person,

    /// <summary>A team, visible to every reader of the task.</summary>
    Team,

    /// <summary>A project, hidden when the reader may not read that project.</summary>
    Project,

    /// <summary>A custom field, hidden when the reader may not read its project.</summary>
    CustomField,

    /// <summary>A tag, hidden when no home the reader may read lists it.</summary>
    Tag,

    /// <summary>Another task, whose name is redacted when the reader may not read it.</summary>
    RelatedTask,

    /// <summary>A subtask of the task, hidden when the reader reads the task only by following below it and may not read the subtask.</summary>
    Subtask,

    /// <summary>Another task named as the reason, redacted when the reader may not read it.</summary>
    ReasonTask,

    /// <summary>A Form, whose name is redacted when the reader may not read its project and did not send it.</summary>
    Form,
}
