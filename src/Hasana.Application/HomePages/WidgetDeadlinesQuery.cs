namespace Hasana.Application.HomePages;

/// <summary>Which teams' deadlines to list, and which of them.</summary>
public sealed class WidgetDeadlinesQuery : WidgetTeamsQuery
{
    /// <summary>Whether to list what is past instead of what is coming.</summary>
    public bool IsPast { get; set; }

    /// <summary>Whether to list every deadline, not only the first.</summary>
    public bool IsWhole { get; set; }
}
