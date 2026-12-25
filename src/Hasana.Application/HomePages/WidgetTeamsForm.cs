namespace Hasana.Application.HomePages;

/// <summary>What ticking teams of a Widget about teams asks besides which Widget: the ids of the teams to tick beside those ticked already.</summary>
public sealed class WidgetTeamsForm : WidgetForm
{
    public List<long> TeamIds { get; set; } = [];
}
