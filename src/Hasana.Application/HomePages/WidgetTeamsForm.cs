namespace Hasana.Application.HomePages;

/// <summary>What choosing the teams of a Widget about teams asks besides which: the ids of the teams ticked; none to follow the person's own.</summary>
public sealed class WidgetTeamsForm : WidgetForm
{
    public List<long> TeamIds { get; set; } = [];
}
