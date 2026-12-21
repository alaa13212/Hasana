namespace Hasana.Application.Tasks;

/// <summary>Open task counts against the organisation's Member capacity for the people whose load the caller may see.</summary>
public sealed record AssigneeLoads(int MemberCapacity, IReadOnlyDictionary<long, int> OpenTasks)
{
    /// <summary>No counts, for callers who may not see any.</summary>
    public static readonly AssigneeLoads NONE = new(0, new Dictionary<long, int>());
}
