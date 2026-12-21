namespace Hasana.Infrastructure.Intake;

/// <summary>Reads open task counts against Member capacity, shared by Intake and the assignee picker.</summary>
internal interface IMemberLoadReader
{
    /// <summary>The organisation's Member capacity.</summary>
    Task<int> ReadMemberCapacityAsync(CancellationToken cancellationToken);

    /// <summary>Open task counts for each person in <paramref name="personIds" /> with at least one open task.</summary>
    Task<Dictionary<long, int>> ReadOpenTasksAsync(IQueryable<long> personIds, CancellationToken cancellationToken);

    /// <summary>Open, due-this-week and in-review counts for each person in <paramref name="memberIds" /> with at least one open task.</summary>
    Task<Dictionary<long, TaskLoadCounts>> ReadTaskCountsAsync(long[] memberIds, DateOnly weekEnd, CancellationToken cancellationToken);
}
