namespace Hasana.Infrastructure.MyWork;

/// <summary>The order the caller's own My Tasks lists its tasks in.</summary>
internal interface IMyTaskOrder
{
    /// <summary>The ids of the open tasks on the caller's My Tasks and of those completed lately, group by group: in each section those that are the caller's move, then those waiting on others.</summary>
    Task<IReadOnlyList<long>> ReadOrderAsync(CancellationToken cancellationToken);
}
