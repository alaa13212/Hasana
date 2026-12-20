using Hasana.Application.Workload;

namespace Hasana.Server.Client.Extensions;

/// <summary>How each kind of work is drawn on a Workload.</summary>
public static class WorkloadTaskKindExtensions
{
    /// <summary>The class that gives <paramref name="kind" /> its colour in the legend, the week bars and the task bars.</summary>
    public static string ToCssClass(this WorkloadTaskKind kind) => kind switch
    {
        WorkloadTaskKind.InView => "is-view",
        WorkloadTaskKind.Other => "is-other",
        WorkloadTaskKind.Private => "is-private",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "No class draws this kind of work."),
    };
}
