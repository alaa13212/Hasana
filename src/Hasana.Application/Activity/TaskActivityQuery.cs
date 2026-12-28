namespace Hasana.Application.Activity;

/// <summary>Which page of a task's Activity history to read.</summary>
public sealed class TaskActivityQuery : ActivityQuery
{
    /// <summary>The part of the task's feed whose changes are read.</summary>
    public FeedMode Mode { get; set; }
}
