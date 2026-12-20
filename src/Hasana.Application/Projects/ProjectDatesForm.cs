using Hasana.Application.Tasks;

namespace Hasana.Application.Projects;

/// <summary>A change of a Delivery project's start date, Target finish or both.</summary>
public sealed class ProjectDatesForm
{
    public long ProjectId { get; set; }

    /// <summary>The new start date; left out, it stays.</summary>
    public DateUpdate? Start { get; set; }

    /// <summary>The new Target finish; left out, it stays.</summary>
    public DateUpdate? TargetFinish { get; set; }
}
