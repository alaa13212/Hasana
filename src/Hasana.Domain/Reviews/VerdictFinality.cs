namespace Hasana.Domain.Reviews;

/// <summary>What was done about a verdict, after which its reviewer may no longer change it.</summary>
public enum VerdictFinality
{
    /// <summary>A person set the task's status by hand.</summary>
    StatusSet,

    /// <summary>The next copy of a repeating task was made.</summary>
    NextCopyMade,
}
