using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Dependencies;

/// <summary>What the dependencies that exist leave room for among those a change is about to add, kept up to date as it adds them.</summary>
/// <param name="reached">The tasks that wait, directly or through others, on each blocked task of those to add, as far as they are blocking tasks of them.</param>
/// <param name="counts">How many dependencies each task has, those with none left out.</param>
internal sealed class DependencyRoom(ILookup<long, long> reached, Dictionary<long, int> counts)
{
    private readonly List<Dependency> _added = [];

    /// <summary>Why <paramref name="candidate" />, one of those the room was read for and which its tasks do not have yet, may not be added.</summary>
    public DependencyFault FaultOf(Dependency candidate)
    {
        if (WouldCircle(candidate))
            return DependencyFault.Circle;

        return HasMost(candidate.BlockingTaskId) || HasMost(candidate.BlockedTaskId) ? DependencyFault.PastLimit : DependencyFault.None;
    }

    /// <summary>Counts <paramref name="link" /> among the dependencies that exist.</summary>
    public void Add(Dependency link)
    {
        _added.Add(link);
        counts[link.BlockingTaskId] = counts.GetValueOrDefault(link.BlockingTaskId) + 1;
        counts[link.BlockedTaskId] = counts.GetValueOrDefault(link.BlockedTaskId) + 1;
    }

    /// <summary>Whether <paramref name="candidate" /> would make a task wait on itself, directly or through others.</summary>
    private bool WouldCircle(Dependency candidate)
    {
        HashSet<long> seen = [candidate.BlockedTaskId];
        Queue<long> ahead = new(seen);
        while (ahead.TryDequeue(out long taskId))
        {
            if (taskId == candidate.BlockingTaskId)
                return true;

            foreach (long next in reached[taskId].Concat(_added.Where(link => link.BlockingTaskId == taskId).Select(link => link.BlockedTaskId)).Where(seen.Add))
                ahead.Enqueue(next);
        }

        return false;
    }

    /// <summary>Whether the task has the most dependencies it may, as blocked and as blocking task together.</summary>
    private bool HasMost(long taskId) => counts.GetValueOrDefault(taskId) >= Dependency.MAX_PER_TASK;
}
