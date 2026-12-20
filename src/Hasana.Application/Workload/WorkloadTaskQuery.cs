namespace Hasana.Application.Workload;

/// <summary>A task on the Workload of a team.</summary>
public sealed class WorkloadTaskQuery
{
    public long TeamId { get; set; }

    public long TaskId { get; set; }
}
