using Hasana.Application.Filtering;

namespace Hasana.Application.MyWork;

/// <summary>What opening My Tasks asks.</summary>
public sealed class MyTasksQuery
{
    /// <summary>The filter builder's conditions; null for none.</summary>
    public FilterGroup? Where { get; set; }

    /// <summary>How many tasks to skip, counting those that are the caller's move first, then those waiting on others, then those completed, each group by group; 0 for the first.</summary>
    public int Offset { get; set; }

    /// <summary>How many tasks to show; null for all.</summary>
    public int? Count { get; set; }
}
