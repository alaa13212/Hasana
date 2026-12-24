namespace Hasana.Infrastructure.Reviews;

/// <summary>What keeps a person from giving a verdict or a decision on a task.</summary>
internal enum ReviewerBar
{
    Deactivated,

    /// <summary>They are a Guest of the task's owning or assigning team, and neither lead nor dispatch it from above.</summary>
    Guest,
}
