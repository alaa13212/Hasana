namespace Hasana.Application.HomePages;

/// <summary>Which teams' projects to list, and how many.</summary>
public sealed class WidgetProjectsQuery : WidgetTeamsQuery
{
    /// <summary>Whether to list every project, not only the first.</summary>
    public bool IsWhole { get; set; }
}
