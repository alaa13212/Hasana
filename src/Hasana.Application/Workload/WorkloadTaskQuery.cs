namespace Hasana.Application.Workload;

/// <summary>A task on a team's or a portfolio's Workload.</summary>
public sealed class WorkloadTaskQuery
{
    /// <summary>The team or portfolio whose Workload shows the task.</summary>
    public WorkloadScope Scope { get; set; }

    public long TaskId { get; set; }
}
