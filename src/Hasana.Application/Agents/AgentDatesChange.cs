using Hasana.Application.Tasks;

namespace Hasana.Application.Agents;

/// <summary>A change of a task's dates by an agent.</summary>
public sealed class AgentDatesChange
{
    public long TaskId { get; set; }

    /// <summary>The new Due date, its date left out to clear it; left out, it stays.</summary>
    public DateUpdate? Due { get; set; }

    /// <summary>The new Start date, its date left out to clear it; left out, it stays unless the Due date takes it along.</summary>
    public DateUpdate? Start { get; set; }

    /// <summary>An optional preset reason from Organisation settings, or Other, when the Due date changes.</summary>
    public string? ReasonPreset { get; set; }

    /// <summary>Optional free-text explanation, when the Due date changes.</summary>
    public string ReasonText { get; set; } = string.Empty;
}
