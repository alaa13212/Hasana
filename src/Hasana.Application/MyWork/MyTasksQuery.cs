using Hasana.Application.Filtering;

namespace Hasana.Application.MyWork;

/// <summary>What opening My Tasks asks.</summary>
public sealed class MyTasksQuery
{
    /// <summary>The filter builder's conditions; null for none.</summary>
    public FilterGroup? Where { get; set; }
}
