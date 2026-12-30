namespace Hasana.Application.Rules;

/// <summary>What trying a Rule on a task came to.</summary>
public enum RuleTrialOutcome
{
    /// <summary>The task passes the Rule's own conditions and takes the route told.</summary>
    Passed,

    /// <summary>The task does not pass the Rule's own conditions.</summary>
    NotPassed,

    /// <summary>A condition misses what it compares with, or a Branch has none.</summary>
    Unfinished,

    /// <summary>A condition names something that is gone or that the person may not read.</summary>
    Gone,

    /// <summary>A condition is on a Custom field the person may not know.</summary>
    Hidden,

    /// <summary>The Rule is not about the task as it is now, such as one that has left the Intake.</summary>
    NotAbout,
}
