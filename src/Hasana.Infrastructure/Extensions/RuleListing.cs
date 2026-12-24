namespace Hasana.Infrastructure.Extensions;

/// <summary>A task that the Rules of a project are about: those that run on subtasks, or those that do not.</summary>
internal sealed class RuleListing
{
    public long TaskId { get; init; }

    public long ProjectId { get; init; }

    /// <summary>Whether the row speaks of the Rules that run on subtasks.</summary>
    public bool CanRunOnSubtasks { get; init; }
}
