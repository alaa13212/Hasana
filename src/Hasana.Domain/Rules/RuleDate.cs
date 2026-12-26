namespace Hasana.Domain.Rules;

/// <summary>A date of a task that starts a <see cref="Rule" />, or that one sets.</summary>
public enum RuleDate
{
    /// <summary>The date the team committed to deliver the task.</summary>
    Due,

    /// <summary>The day the task's work is planned to begin.</summary>
    Start,

    /// <summary>The date the Requester needs the task delivered.</summary>
    Requested,

    /// <summary>The date a review or decision on the task is wanted from the Rule's person by. The task itself has none.</summary>
    ReviewDue,
}
