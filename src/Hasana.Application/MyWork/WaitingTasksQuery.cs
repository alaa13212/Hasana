namespace Hasana.Application.MyWork;

/// <summary>What asking for one's own tasks that wait on others asks: how many of them to list.</summary>
public sealed class WaitingTasksQuery
{
    public int Count { get; set; }
}
