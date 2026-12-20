namespace Hasana.Application.Workload;

/// <summary>How a task stands to the view a Workload is opened on.</summary>
public enum WorkloadTaskKind
{
    /// <summary>Listed in a project of the view.</summary>
    InView,

    /// <summary>Listed only in other projects.</summary>
    Other,

    /// <summary>A task the reader may not read.</summary>
    Private,
}
